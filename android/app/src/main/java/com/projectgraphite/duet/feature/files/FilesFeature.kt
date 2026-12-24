package com.projectgraphite.duet.feature.files

import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.ClipData
import android.content.ContentResolver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.OpenableColumns
import androidx.core.app.NotificationCompat
import androidx.core.content.IntentCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Connection
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.protocol.DuetJson
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.pcAppAtLeast
import com.projectgraphite.duet.core.link.copyExactly
import com.projectgraphite.duet.core.link.skipExactly
import com.projectgraphite.duet.core.link.writeMessage
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.updateAndGet
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.FileNotFoundException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicBoolean
import javax.net.ssl.SSLSocket

class FilesFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val offers = ConcurrentHashMap<String, Offer>()
    private var scope: CoroutineScope? = null
    private val records = context.getSharedPreferences("files", Context.MODE_PRIVATE)
    private val _history = MutableStateFlow(records.getString(HISTORY, null)?.let { runCatching { DuetJson.decodeFromString<List<Transfer>>(it) }.getOrNull() }.orEmpty())
    val history: StateFlow<List<Transfer>> = _history.asStateFlow()
    val status = host.status

    override val messageTypes = setOf("fileReceived")
    override val connectionTypes = setOf("fileGet", "filePut")
    override val actions = setOf(ACTION_OFFER_FILES)

    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun receive(type: String, body: JsonObject) {
        offers[body.decode<FileReceived>().id]?.let(::recordSent)
    }

    override fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit {
        if (type == "fileGet") {
            val request = body.decode<FileGet>()
            return { serveFile(it, request) }
        }
        val request = body.decode<FilePut>()
        return { receiveFile(it.socket, it.input, it.output, request) }
    }

    override fun perform(intent: Intent) {
        val clip = intent.clipData
        val uris = if (clip == null) emptyList() else (0 until clip.itemCount).mapNotNull { clip.getItemAt(it).uri }
        host.feedback(when {
            offerFiles(uris) -> context.getString(R.string.files_sending)
            else -> context.getString(R.string.not_connected_to_pc)
        })
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val uris = when (intent.action) {
            Intent.ACTION_SEND -> listOfNotNull(IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java))
            Intent.ACTION_SEND_MULTIPLE -> IntentCompat.getParcelableArrayListExtra(intent, Intent.EXTRA_STREAM, Uri::class.java).orEmpty()
            else -> emptyList()
        }.filter { it.scheme == ContentResolver.SCHEME_CONTENT }
        if (uris.isEmpty()) return false
        if (host.connectedPc.value == null) {
            host.feedback(host.status.value.unavailable?.resolve(context) ?: context.getString(R.string.not_connected_to_pc))
            return true
        }
        try {
            val offer = Intent(context, LinkService::class.java).setAction(ACTION_OFFER_FILES).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            offer.clipData = uris.drop(1).fold(ClipData.newRawUri("files", uris.first())) { clip, uri -> clip.apply { addItem(ClipData.Item(uri)) } }
            context.startService(offer)
        } catch (denied: SecurityException) {
            host.feedback(context.getString(R.string.files_cant_read))
        }
        return true
    }

    override val home: Flow<FeatureHome> = host.status.map { link ->
        FeatureHome(
            quick = listOf(Quick(context.getString(R.string.quick_files), context.getString(R.string.files_send), DuetIcons.upload, unavailable = link.unavailable?.resolve(context)) { sendFiles(context) }),
            needs = if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) {
                listOf(Need(context.getString(R.string.files_need_title), context.getString(R.string.files_need_why), listOf(Manifest.permission.WRITE_EXTERNAL_STORAGE)))
            } else {
                emptyList()
            },
        )
    }

    private fun offerFiles(uris: List<Uri>): Boolean {
        if (host.connectedPc.value == null) return false
        val linkScope = scope ?: return false
        linkScope.launch {
            uris.forEach { uri ->
                val offer = try {
                    describe(uri)
                } catch (denied: SecurityException) {
                    null
                } catch (unreadable: IOException) {
                    null
                }
                if (offer == null) {
                    host.feedback(context.getString(R.string.files_cant_read))
                    return@forEach
                }
                offers[offer.id] = offer
                host.post(FileOffer(offer.id, offer.name, offer.size, offer.mime))
            }
        }
        return true
    }

    private fun serveFile(connection: Connection, request: FileGet) {
        val offer = offers[request.id] ?: return
        val file = try {
            context.contentResolver.openInputStream(offer.uri)
        } catch (denied: SecurityException) {
            null
        } catch (gone: FileNotFoundException) {
            null
        } ?: return host.feedback(context.getString(R.string.files_cant_read))
        connection.socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
        file.use {
            it.skipExactly(connection.from)
            copyExactly(it, connection.output, offer.size - connection.from)
        }
        connection.output.flush()
        if (!pcAppAtLeast(host.connectedPcApp.value, 2, 23)) recordSent(offer)
    }

    private fun recordSent(offer: Offer) {
        if (offer.recorded.compareAndSet(false, true)) record(Transfer(offer.name, true, System.currentTimeMillis(), null))
    }

    private fun receiveFile(socket: SSLSocket, input: InputStream, output: OutputStream, request: FilePut) {
        socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q &&
            context.checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE) != PackageManager.PERMISSION_GRANTED
        ) {
            copyExactly(input, Discard, request.size)
            return output.writeMessage(Rejected("storage-permission"))
        }
        val body = CountingInputStream(input)
        val saved = try {
            Downloads.save(context, request.name, request.mime, request.size, body)
        } catch (failed: IOException) {
            copyExactly(input, Discard, request.size - body.count)
            return output.writeMessage(Rejected("save-failed"))
        }
        output.writeMessage(FileSaved(saved.name))
        record(Transfer(saved.name, false, System.currentTimeMillis(), saved.uri?.toString()))
        showReceived(saved)
    }

    fun sendFiles(context: Context) {
        context.startActivity(Intent(context, FilePickActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    fun openReceived(context: Context, transfer: Transfer) {
        transfer.uri?.let { context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(it)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }

    private fun record(transfer: Transfer) {
        val next = _history.updateAndGet { (listOf(transfer) + it).take(MAX_HISTORY) }
        records.edit { putString(HISTORY, DuetJson.encodeToString(next)) }
    }

    private fun describe(uri: Uri): Offer {
        val resolver = context.contentResolver
        val (name, reportedSize) = resolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { cursor ->
            if (!cursor.moveToFirst()) null
            else (cursor.getString(0) ?: uri.lastPathSegment ?: "file") to (if (cursor.isNull(1)) -1L else cursor.getLong(1))
        } ?: ((uri.lastPathSegment ?: "file") to -1L)
        val size = if (reportedSize >= 0) reportedSize else (resolver.openInputStream(uri) ?: throw FileNotFoundException()).use { it.skipAll() }
        return Offer(UUID.randomUUID().toString(), uri, name, size, resolver.getType(uri) ?: "application/octet-stream")
    }

    private fun InputStream.skipAll(): Long {
        val buffer = ByteArray(64 * 1024)
        var total = 0L
        while (true) {
            val read = read(buffer)
            if (read == -1) return total
            total += read
        }
    }

    private fun showReceived(file: SavedFile) = notifications.show(
        FILE_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Files))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.files_received, file.name))
            .setContentText(context.getString(R.string.files_saved))
            .setAutoCancel(true)
            .apply { file.uri?.let { setContentIntent(view(it)) } }
            .build(),
        file.uri?.toString() ?: file.name,
    )

    private fun view(uri: Uri) = PendingIntent.getActivity(
        context, 0, Intent(Intent.ACTION_VIEW, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    )

    private class Offer(val id: String, val uri: Uri, val name: String, val size: Long, val mime: String) {
        val recorded = AtomicBoolean()
    }

    private object Discard : OutputStream() {
        override fun write(byte: Int) = Unit

        override fun write(buffer: ByteArray, offset: Int, length: Int) = Unit
    }

    private class CountingInputStream(private val source: InputStream) : InputStream() {
        var count = 0L
            private set

        override fun read(): Int = source.read().also { if (it != -1) count++ }

        override fun read(buffer: ByteArray, offset: Int, length: Int): Int = source.read(buffer, offset, length).also { if (it > 0) count += it }
    }

    companion object {
        const val FILES = "files"
        private const val ACTION_OFFER_FILES = "com.projectgraphite.duet.OFFER_FILES"
        private const val TRANSFER_TIMEOUT_MILLIS = 30_000
        private const val FILE_ID = 4
        private const val HISTORY = "history"
        private const val MAX_HISTORY = 50
    }
}
