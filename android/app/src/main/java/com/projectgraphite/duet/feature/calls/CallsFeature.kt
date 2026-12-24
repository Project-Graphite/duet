package com.projectgraphite.duet.feature.calls

import android.Manifest
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.app.NotificationManager
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.media.AudioManager
import android.net.Uri
import android.os.Bundle
import android.provider.CallLog
import android.provider.ContactsContract
import android.telecom.TelecomManager
import android.telephony.TelephonyManager
import android.util.Base64
import android.util.Log
import androidx.core.content.ContextCompat
import androidx.core.content.edit
import androidx.core.net.toUri
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.EMERGENCY_REFUSAL
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.dialable
import com.projectgraphite.duet.core.isEmergency
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.ByteArrayOutputStream

class CallsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val resolver = context.contentResolver
    private val telecom = context.getSystemService(TelecomManager::class.java)
    private val audio = context.getSystemService(AudioManager::class.java)
    private val notifications = context.getSystemService(NotificationManager::class.java)
    private val calls = context.getSharedPreferences("calls", Context.MODE_PRIVATE)
    private val access = MutableStateFlow(allowed(Manifest.permission.READ_CALL_LOG))
    private val asked = MutableStateFlow(false)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var lastState = "idle"
    @Volatile private var caller = Caller("", "", 0)
    @Volatile private var endedByPc = false
    private var withheld: Job? = null

    override val module = Module("calls", context.getString(R.string.calls_title))
    override val messageTypes = setOf("contacts", "callLog", "call", "callAnswer", "callEnd", "callSilence")

    private val phoneState = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            val state = when (intent.getStringExtra(TelephonyManager.EXTRA_STATE)) {
                TelephonyManager.EXTRA_STATE_RINGING -> "ringing"
                TelephonyManager.EXTRA_STATE_OFFHOOK -> "active"
                else -> "idle"
            }
            @Suppress("DEPRECATION")
            val number = intent.getStringExtra(TelephonyManager.EXTRA_INCOMING_NUMBER).orEmpty().take(MAX_TEXT)
            withheld?.cancel()
            if (number.isEmpty() && state == "ringing" && lastState == "idle") {
                if (allowed(Manifest.permission.READ_CALL_LOG)) withheld = scope?.launch(Dispatchers.Main) {
                    delay(NUMBER_MILLIS)
                    ring("")
                }
                return
            }
            val answeredWithheld = state == "active" && lastState == "ringing" && caller.number.isEmpty()
            if (state != "idle" && number.isEmpty() && !answeredWithheld || state == "idle" && lastState == "idle") return
            val previous = lastState
            lastState = state
            if (state != "ringing") restoreRinger()
            val linkScope = scope ?: return
            when {
                state == "ringing" -> ring(number)
                state == "active" -> linkScope.launch { host.post(CallState(state, number, nameOf(number), controls = allowed(Manifest.permission.ANSWER_PHONE_CALLS))) }
                else -> {
                    val unanswered = previous == "ringing" && !endedByPc
                    val missed = caller
                    linkScope.launch {
                        host.post(CallState(state, "", ""))
                        if (unanswered) reportMissed(missed)
                    }
                }
            }
        }
    }

    private fun ring(number: String) {
        lastState = "ringing"
        endedByPc = false
        caller = Caller(number, "", System.currentTimeMillis())
        scope?.launch {
            val (name, photo) = contact(number)
            caller = Caller(number, name, caller.since)
            host.post(CallState("ringing", number, name, photo?.let(::encodePhoto).orEmpty(), allowed(Manifest.permission.ANSWER_PHONE_CALLS), canSilence()))
        }
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        restoreRinger()
        ContextCompat.registerReceiver(context, phoneState, IntentFilter(TelephonyManager.ACTION_PHONE_STATE_CHANGED), ContextCompat.RECEIVER_EXPORTED)
    }

    override fun stop() {
        context.unregisterReceiver(phoneState)
        scope = null
    }

    override fun refresh() {
        access.value = allowed(Manifest.permission.READ_CALL_LOG)
    }

    override fun receive(type: String, body: JsonObject) {
        val linkScope = scope ?: return
        if (CALL_PERMISSIONS.any { !allowed(it) }) asked.value = true
        when (type) {
            "contacts" -> {
                val request = body.decode<ContactsRequest>()
                linkScope.launch { host.post(ContactList(request.request, if (allowed(Manifest.permission.READ_CONTACTS)) contacts(request.query.take(MAX_TEXT)) else emptyList())) }
            }
            "callLog" -> {
                val request = body.decode<CallLogRequest>()
                linkScope.launch { host.post(CallLogList(request.request, if (allowed(Manifest.permission.READ_CALL_LOG)) calls(request.before) else emptyList())) }
            }
            "call" -> {
                val raw = body.decode<PlaceCall>().number.take(MAX_TEXT)
                val number = dialable(raw)
                val error = when {
                    number == null -> "invalid"
                    context.isEmergency(number) -> "emergency"
                    !allowed(Manifest.permission.CALL_PHONE) -> "no-access"
                    else -> null
                }
                if (error != null) host.post(CallError(raw, error, if (error == "emergency") EMERGENCY_REFUSAL else null)) else telecom.placeCall(Uri.fromParts("tel", number, null), Bundle())
            }
            "callAnswer" -> control("answer", lastState == "ringing") {
                @Suppress("DEPRECATION")
                telecom.acceptRingingCall()
                true
            }
            "callEnd" -> control("end", lastState != "idle") {
                @Suppress("DEPRECATION")
                telecom.endCall().also { endedByPc = it }
            }
            "callSilence" -> silence()
        }
    }

    override val home: Flow<FeatureHome> = combine(host.status, access, asked) { link, allowed, wanted ->
        FeatureHome(
            card = FeatureCard(
                context.getString(R.string.calls_title),
                context.getString(
                    when {
                        !allowed -> R.string.calls_needs_access
                        link.state != LinkState.Connected -> R.string.calls_not_connected
                        else -> R.string.calls_shared
                    },
                ),
                detail = context.getString(R.string.calls_detail),
            ),
            needs = listOf(Need(context.getString(R.string.calls_title), context.getString(R.string.calls_need_why), CALL_PERMISSIONS, onFirstUse = true, wanted = wanted && !allowed)),
        )
    }

    private fun allowed(permission: String) = context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    private fun contacts(query: String): List<Contact> {
        val numbers = LinkedHashMap<String, MutableList<String>>()
        resolver.query(
            ContactsContract.CommonDataKinds.Phone.CONTENT_URI,
            arrayOf(ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME, ContactsContract.CommonDataKinds.Phone.NUMBER),
            if (query.isBlank()) null else "${ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME} LIKE ? OR ${ContactsContract.CommonDataKinds.Phone.NUMBER} LIKE ?",
            if (query.isBlank()) null else arrayOf("%$query%", "%$query%"),
            "${ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME} ASC",
        )?.use { cursor ->
            while (cursor.moveToNext()) {
                val name = cursor.getString(0).orEmpty().take(MAX_TEXT)
                if (name !in numbers && numbers.size >= MAX_CONTACTS) break
                numbers.getOrPut(name) { mutableListOf() }.takeIf { it.size < MAX_NUMBERS }?.add(cursor.getString(1).orEmpty().take(MAX_TEXT))
            }
        }
        return numbers.map { (name, list) -> Contact(name, list.distinct()) }
    }

    private fun calls(before: Long?): List<CallEntry> =
        resolver.query(
            CallLog.Calls.CONTENT_URI,
            arrayOf(CallLog.Calls.NUMBER, CallLog.Calls.CACHED_NAME, CallLog.Calls.TYPE, CallLog.Calls.DATE, CallLog.Calls.DURATION),
            "${CallLog.Calls.DATE} < ?",
            arrayOf((before ?: Long.MAX_VALUE).toString()),
            "${CallLog.Calls.DATE} DESC",
        )?.use { cursor ->
            generateSequence { if (cursor.moveToNext()) cursor else null }.take(MAX_CALLS).map {
                CallEntry(
                    it.getString(0).orEmpty().take(MAX_TEXT),
                    it.getString(1).orEmpty().take(MAX_TEXT),
                    when (it.getInt(2)) {
                        CallLog.Calls.INCOMING_TYPE -> "incoming"
                        CallLog.Calls.OUTGOING_TYPE -> "outgoing"
                        CallLog.Calls.MISSED_TYPE -> "missed"
                        else -> "rejected"
                    },
                    it.getLong(3),
                    it.getLong(4),
                )
            }.toList()
        }.orEmpty()

    private fun control(action: String, applies: Boolean, run: () -> Boolean) {
        val error = when {
            !allowed(Manifest.permission.ANSWER_PHONE_CALLS) -> "no-access"
            !applies -> "no-call"
            !run() -> "failed"
            else -> null
        }
        host.post(CallResult(action, error == null, error))
    }

    private fun canSilence() = notifications.isNotificationPolicyAccessGranted && audio.ringerMode == AudioManager.RINGER_MODE_NORMAL

    private fun silence() {
        val error = when {
            lastState != "ringing" -> "no-call"
            !notifications.isNotificationPolicyAccessGranted -> "no-access"
            audio.ringerMode == AudioManager.RINGER_MODE_NORMAL && !silenceRinger() -> "failed"
            else -> null
        }
        host.post(CallResult("silence", error == null, error))
    }

    private fun silenceRinger(): Boolean {
        calls.edit { putInt(SILENCED, audio.ringerMode) }
        audio.ringerMode = AudioManager.RINGER_MODE_SILENT
        return (audio.ringerMode != AudioManager.RINGER_MODE_NORMAL).also { if (!it) calls.edit { remove(SILENCED) } }
    }

    private fun restoreRinger() {
        val mode = calls.getInt(SILENCED, -1).takeIf { it >= 0 } ?: return
        calls.edit { remove(SILENCED) }
        if (audio.ringerMode == AudioManager.RINGER_MODE_SILENT && notifications.isNotificationPolicyAccessGranted) audio.ringerMode = mode
    }

    private suspend fun reportMissed(missed: Caller) {
        if (!allowed(Manifest.permission.READ_CALL_LOG)) return
        repeat(MISSED_ATTEMPTS) {
            delay(MISSED_RETRY_MILLIS)
            val type = resolver.query(
                CallLog.Calls.CONTENT_URI,
                arrayOf(CallLog.Calls.TYPE, CallLog.Calls.DATE),
                "${CallLog.Calls.DATE} >= ?",
                arrayOf(missed.since.toString()),
                "${CallLog.Calls.DATE} DESC",
            )?.use { if (it.moveToFirst()) it.getInt(0) to it.getLong(1) else null }
            if (type != null) {
                if (type.first == CallLog.Calls.MISSED_TYPE) host.post(CallMissed(missed.number, missed.name, type.second))
                return
            }
        }
    }

    private fun contact(number: String): Pair<String, String?> {
        if (number.isBlank() || !allowed(Manifest.permission.READ_CONTACTS)) return "" to null
        val uri = Uri.withAppendedPath(ContactsContract.PhoneLookup.CONTENT_FILTER_URI, Uri.encode(number))
        return resolver.query(uri, arrayOf(ContactsContract.PhoneLookup.DISPLAY_NAME, ContactsContract.PhoneLookup.PHOTO_THUMBNAIL_URI), null, null, null)
            ?.use { if (it.moveToFirst()) it.getString(0).orEmpty().take(MAX_TEXT) to it.getString(1) else null } ?: ("" to null)
    }

    private fun encodePhoto(uri: String): String? {
        val bitmap = runCatching { resolver.openInputStream(uri.toUri())?.use(BitmapFactory::decodeStream) }.getOrNull() ?: return null
        val bytes = ByteArrayOutputStream().also { Bitmap.createScaledBitmap(bitmap, PHOTO_PIXELS, PHOTO_PIXELS, true).compress(Bitmap.CompressFormat.JPEG, 80, it) }.toByteArray()
        return bytes.takeIf { it.size <= MAX_PHOTO_BYTES }?.let { Base64.encodeToString(it, Base64.NO_WRAP) }
    }

    private fun nameOf(number: String) = contact(number).first

    private class Caller(val number: String, val name: String, val since: Long)

    private companion object {
        val CALL_PERMISSIONS = listOf(
            Manifest.permission.READ_PHONE_STATE, Manifest.permission.READ_CALL_LOG, Manifest.permission.CALL_PHONE,
            Manifest.permission.ANSWER_PHONE_CALLS, Manifest.permission.READ_CONTACTS,
        )
        const val MAX_TEXT = 80
        const val MAX_CONTACTS = 50
        const val MAX_NUMBERS = 5
        const val MAX_CALLS = 50
        const val SILENCED = "silencedRinger"
        const val NUMBER_MILLIS = 700L
        const val MISSED_ATTEMPTS = 4
        const val MISSED_RETRY_MILLIS = 750L
        const val PHOTO_PIXELS = 96
        const val MAX_PHOTO_BYTES = 24 * 1024
    }
}
