package com.projectgraphite.duet.feature.messages

import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.core.RouteKind
import android.Manifest
import android.app.Activity
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.ContactsContract
import android.provider.Telephony
import android.telephony.SmsManager
import androidx.core.content.ContextCompat
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.PageCursor
import com.projectgraphite.duet.core.RateLimit
import com.projectgraphite.duet.core.dialable
import com.projectgraphite.duet.core.isEmergency
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger

class MessagesFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val resolver = context.contentResolver
    private val access = MutableStateFlow(readable())
    private val asked = MutableStateFlow(false)
    private val sending = ConcurrentHashMap<Int, SendProgress>()
    private val codes = AtomicInteger()
    @Volatile private var scope: CoroutineScope? = null
    private val limit = RateLimit(MESSAGES_PER_MINUTE, 60_000)

    override val module = Module("messages", "Messages", DuetIcons.message)
    override val messageTypes = setOf("smsThreads", "smsThread", "smsSend")

    private val sent = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            val code = intent.getIntExtra(EXTRA_CODE, -1)
            val progress = sending[code] ?: return
            if (resultCode != Activity.RESULT_OK) progress.failed = true
            if (--progress.parts > 0) return
            sending.remove(code)
            host.post(SmsResult(progress.request, !progress.failed, if (progress.failed) "not-sent" else null))
        }
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        ContextCompat.registerReceiver(context, sent, IntentFilter(SMS_SENT), ContextCompat.RECEIVER_NOT_EXPORTED)
    }

    override fun stop() {
        context.unregisterReceiver(sent)
        scope = null
    }

    override fun refresh() {
        access.value = readable()
    }

    override fun connected(route: RouteKind) = limit.reset()

    override fun receive(type: String, body: JsonObject) {
        val linkScope = scope ?: return
        if (!readable()) asked.value = true
        when (type) {
            "smsThreads" -> {
                val request = body.decode<SmsThreadsRequest>()
                linkScope.launch { host.post(SmsThreadList(request.request, if (readable()) threads() else emptyList())) }
            }
            "smsThread" -> {
                val request = body.decode<SmsThreadRequest>()
                val after = request.cursor?.let(PageCursor::parse)
                if (request.cursor != null && after == null) {
                    host.post(SmsMessages(request.request, request.threadId, emptyList(), error = "invalid"))
                    return
                }
                linkScope.launch {
                    val (items, next) = if (readable()) messages(request.threadId, after) else emptyList<SmsMessage>() to null
                    host.post(SmsMessages(request.request, request.threadId, items, next))
                }
            }
            "smsSend" -> send(body.decode())
        }
    }

    fun received(intent: Intent) {
        if (!readable() || host.status.value.state != LinkState.Connected) return
        val parts = Telephony.Sms.Intents.getMessagesFromIntent(intent) ?: return
        val first = parts.firstOrNull() ?: return
        val address = first.displayOriginatingAddress.orEmpty().take(MAX_ADDRESS)
        val body = parts.joinToString("") { it.displayMessageBody.orEmpty() }.take(MAX_BODY)
        val thread = runCatching { Telephony.Threads.getOrCreateThreadId(context, address).toString() }.getOrDefault("")
        host.post(SmsNew(SmsMessage("", address, body, first.timestampMillis, false), thread, nameOf(address)))
    }

    override val home: Flow<FeatureHome> = combine(host.status, access, asked) { link, allowed, wanted ->
        FeatureHome(
            card = FeatureCard(
                "Messages",
                when {
                    !allowed -> "Needs access"
                    link.state != LinkState.Connected -> "Not connected"
                    else -> "Shared with your PC"
                },
                if (allowed && link.state == LinkState.Connected) Tone.Live else Tone.Calm,
                detail = if (link.away) "MMS pictures: $NEEDS_LOCAL" else "Your PC shows your text messages and sends replies through this phone. Duet keeps no copy. Sending pictures and RCS chats isn't possible; reply to those from their notifications.",
            ),
            needs = listOf(
                Need("Messages", "Lets your PC read and send your text messages through this phone.", MESSAGE_PERMISSIONS, onFirstUse = true, wanted = wanted && !allowed),
                Need("Contacts", "Shows names instead of numbers.", listOf(Manifest.permission.READ_CONTACTS), optional = true, onFirstUse = true),
            ),
        )
    }

    private fun readable() = context.checkSelfPermission(Manifest.permission.READ_SMS) == PackageManager.PERMISSION_GRANTED

    private fun threads(): List<SmsThread> {
        val found = LinkedHashMap<String, SmsThread>()
        val unread = HashMap<String, Int>()
        resolver.query(Telephony.Sms.CONTENT_URI, arrayOf(Telephony.Sms.THREAD_ID, Telephony.Sms.ADDRESS, Telephony.Sms.BODY, Telephony.Sms.DATE, Telephony.Sms.READ), null, null, "${Telephony.Sms.DATE} DESC")?.use { cursor ->
            var scanned = 0
            while (cursor.moveToNext() && scanned++ < MAX_SCAN) {
                val thread = cursor.getLong(0).toString()
                if (cursor.getInt(4) == 0) unread[thread] = (unread[thread] ?: 0) + 1
                if (thread !in found && found.size < MAX_THREADS) {
                    val address = cursor.getString(1).orEmpty().take(MAX_ADDRESS)
                    found[thread] = SmsThread(thread, address, nameOf(address), cursor.getString(2).orEmpty().take(MAX_SNIPPET), cursor.getLong(3), 0)
                }
            }
        }
        return found.values.map { it.copy(unread = unread[it.threadId] ?: 0) }
    }

    private fun messages(threadId: String, after: PageCursor?): Pair<List<SmsMessage>, String?> {
        val thread = threadId.toLongOrNull() ?: return emptyList<SmsMessage>() to null
        val texts = resolver.query(
            Telephony.Sms.CONTENT_URI,
            arrayOf(Telephony.Sms._ID, Telephony.Sms.ADDRESS, Telephony.Sms.BODY, Telephony.Sms.DATE, Telephony.Sms.TYPE),
            "${Telephony.Sms.THREAD_ID} = ? AND ${Telephony.Sms.DATE} <= ?",
            arrayOf(thread.toString(), (after?.date ?: Long.MAX_VALUE).toString()),
            "${Telephony.Sms.DATE} DESC, ${Telephony.Sms._ID} DESC",
        )?.use { cursor ->
            generateSequence { if (cursor.moveToNext()) cursor else null }
                .filter { after == null || after.before(it.getLong(3), SMS, it.getLong(0)) }
                .take(MAX_MESSAGES)
                .map { Paged(it.getLong(3), SMS, it.getLong(0), SmsMessage(it.getLong(0).toString(), it.getString(1).orEmpty().take(MAX_ADDRESS), it.getString(2).orEmpty().take(MAX_BODY), it.getLong(3), it.getInt(4) != Telephony.Sms.MESSAGE_TYPE_INBOX)) }
                .toList()
        }.orEmpty()
        val images = if (host.connectedRoute.value == RouteKind.Relay) emptyList() else pictures(thread, after)
        val merged = (texts + images).sortedWith(compareByDescending<Paged> { it.date }.thenBy { it.kind }.thenByDescending { it.id })
        val page = merged.take(MAX_MESSAGES)
        val next = page.lastOrNull()?.takeIf { merged.size > MAX_MESSAGES || texts.size == MAX_MESSAGES || images.size == MAX_MESSAGES }?.let { PageCursor(it.date, it.kind, it.id).toString() }
        return page.map { it.message } to next
    }

    private fun pictures(thread: Long, after: PageCursor?): List<Paged> =
        resolver.query(
            Telephony.Mms.CONTENT_URI,
            arrayOf(Telephony.Mms._ID, Telephony.Mms.DATE, Telephony.Mms.MESSAGE_BOX),
            "${Telephony.Mms.THREAD_ID} = ? AND ${Telephony.Mms.DATE} <= ?",
            arrayOf(thread.toString(), ((after?.date ?: Long.MAX_VALUE) / 1000).toString()),
            "${Telephony.Mms.DATE} DESC, ${Telephony.Mms._ID} DESC",
        )?.use { cursor ->
            generateSequence { if (cursor.moveToNext()) cursor else null }
                .filter { after == null || after.before(it.getLong(1) * 1000, MMS, it.getLong(0)) }
                .take(MAX_MESSAGES)
                .map {
                    val id = it.getLong(0)
                    val parts = resolver.query(Uri.parse("content://mms/part"), arrayOf("_id", "ct", "text"), "mid = ?", arrayOf(id.toString()), null)?.use { part ->
                        generateSequence { if (part.moveToNext()) part else null }.map { row -> Triple(row.getLong(0).toString(), row.getString(1).orEmpty(), row.getString(2)) }.toList()
                    }.orEmpty()
                    Paged(
                        it.getLong(1) * 1000, MMS, id,
                        SmsMessage(
                            "mms$id", "", parts.firstNotNullOfOrNull { (_, mime, text) -> text.takeIf { mime == "text/plain" } }.orEmpty().take(MAX_BODY), it.getLong(1) * 1000,
                            it.getInt(2) != Telephony.Mms.MESSAGE_BOX_INBOX,
                            parts.filter { (_, mime, _) -> mime.startsWith("image/") }.take(MAX_PARTS).map { (part, mime, _) -> MessagePart(part, mime) },
                        ),
                    )
                }
                .toList()
        }.orEmpty()

    private class Paged(val date: Long, val kind: Int, val id: Long, val message: SmsMessage)

    private fun send(request: SmsSend) {
        val recipients = request.to.split(',', ';').map { it.trim() }.filter(String::isNotEmpty)
        val numbers = recipients.map(::dialable)
        val text = request.text.take(MAX_BODY).takeIf { it.isNotBlank() }
        val manager = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) context.getSystemService(SmsManager::class.java) else @Suppress("DEPRECATION") SmsManager.getDefault()
        val parts = text?.let(manager::divideMessage)
        val refusal = when {
            text == null || parts == null || recipients.isEmpty() || numbers.any { it == null } -> "invalid"
            recipients.size > MAX_RECIPIENTS || parts.size > MAX_PARTS_PER_MESSAGE -> "too-many"
            numbers.any { context.isEmergency(it!!) } -> "emergency"
            context.checkSelfPermission(Manifest.permission.SEND_SMS) != PackageManager.PERMISSION_GRANTED -> "no-access"
            numbers.any { !limit.allow(System.currentTimeMillis()) } -> "rate-limited"
            else -> null
        }
        if (refusal != null) {
            host.post(SmsResult(request.request, false, refusal))
            return
        }
        val code = codes.incrementAndGet()
        sending[code] = SendProgress(request.request, parts!!.size * numbers.size)
        numbers.filterNotNull().forEachIndexed { recipient, number ->
            val intents = ArrayList(parts.indices.map { index ->
                PendingIntent.getBroadcast(
                    context, (code * MAX_RECIPIENTS + recipient) * MAX_PARTS_PER_MESSAGE + index,
                    Intent(SMS_SENT).setPackage(context.packageName).putExtra(EXTRA_CODE, code), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_ONE_SHOT,
                )
            })
            manager.sendMultipartTextMessage(number, null, parts, intents, null)
        }
    }

    private fun nameOf(address: String): String {
        if (address.isBlank() || context.checkSelfPermission(Manifest.permission.READ_CONTACTS) != PackageManager.PERMISSION_GRANTED) return ""
        val uri = Uri.withAppendedPath(ContactsContract.PhoneLookup.CONTENT_FILTER_URI, Uri.encode(address))
        return resolver.query(uri, arrayOf(ContactsContract.PhoneLookup.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null }.orEmpty().take(MAX_ADDRESS)
    }

    private class SendProgress(val request: Int, var parts: Int, var failed: Boolean = false)

    private companion object {
        val MESSAGE_PERMISSIONS = listOf(Manifest.permission.READ_SMS, Manifest.permission.RECEIVE_SMS, Manifest.permission.SEND_SMS)
        const val SMS_SENT = "com.projectgraphite.duet.SMS_SENT"
        const val EXTRA_CODE = "code"
        const val MAX_SCAN = 3_000
        const val MAX_THREADS = 50
        const val MAX_MESSAGES = 50
        const val MAX_PARTS = 5
        const val MAX_PARTS_PER_MESSAGE = 32
        const val MAX_RECIPIENTS = 10
        const val SMS = 0
        const val MMS = 1
        const val MESSAGES_PER_MINUTE = 30
        const val MAX_ADDRESS = 80
        const val MAX_SNIPPET = 160
        const val MAX_BODY = 2_000
    }
}
