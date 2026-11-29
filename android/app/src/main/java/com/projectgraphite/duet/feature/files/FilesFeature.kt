package com.projectgraphite.duet.feature.files

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.NEEDS_LOCAL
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
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.protocol.DuetJson
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.link.copyExactly
import com.projectgraphite.duet.core.link.writeMessage
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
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

    override val connectionTypes = setOf("fileGet", "filePut")
    override val actions = setOf(ACTION_OFFER_FILES)
    override val module = Module("files", "Files", DuetIcons.folder)


    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit {
        if (type == "fileGet") {
            val request = body.decode<FileGet>()
            return { serveFile(it.socket, it.output, request) }
        }
        val request = body.decode<FilePut>()
        return { receiveFile(it.socket, it.input, it.output, request) }
    }

    override fun perform(intent: Intent) {
        val clip = intent.clipData
        val uris = if (clip == null) emptyList() else (0 until clip.itemCount).mapNotNull { clip.getItemAt(it).uri }
        host.feedback(when {
            host.connectedRoute.value == RouteKind.Relay -> NEEDS_LOCAL
            offerFiles(uris) -> "Sending to your PC"
            else -> LinkService.NOT_CONNECTED
        })
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val uris = when (intent.action) {
            Intent.ACTION_SEND -> listOfNotNull(IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java))
            Intent.ACTION_SEND_MULTIPLE -> IntentCompat.getParcelableArrayListExtra(intent, Intent.EXTRA_STREAM, Uri::class.java).orEmpty()
            else -> emptyList()
        }.filter { it.scheme == ContentResolver.SCHEME_CONTENT }
        if (uris.isEmpty()) return false
        if (host.connectedPc.value == null || host.connectedRoute.value == RouteKind.Relay) {
            host.feedback(host.status.value.localUnavailable ?: LinkService.NOT_CONNECTED)
            return true
        }
        try {
            val offer = Intent(context, LinkService::class.java).setAction(ACTION_OFFER_FILES).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            offer.clipData = uris.drop(1).fold(ClipData.newRawUri("files", uris.first())) { clip, uri -> clip.apply { addItem(ClipData.Item(uri)) } }
            context.startService(offer)
        } catch (denied: SecurityException) {
            host.feedback("Duet can't read that file")
        }
        return true
    }

    override val home: Flow<FeatureHome> = host.status.map { link ->
        FeatureHome(
            card = FeatureCard(
                "Files",
                when {
                    link.away -> NEEDS_LOCAL
                    link.state == LinkState.Connected -> "Ready"
                    else -> "Not connected"
                },
                actions = listOf(
                    HomeAction("Send a file", link.localUnavailable) {
                        sendFiles(context)
                    },
                ),
                detail = "Saved to Downloads/Duet".takeUnless { link.away },
            ),
            quick = listOf(Quick("Send file", DuetIcons.upload, unavailable = link.localUnavailable) { sendFiles(context) }),
            widgets = listOf(DashWidget("files", "Recent files", false) { RecentFilesWidget(this, it) }),
            pages = listOf(Page("files", "Files", "", DuetIcons.folder, screen = { FilesScreen(this, it) })),
            needs = if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) {
                listOf(Need("Storage", "Saves files from your PC to Downloads/Duet.", listOf(Manifest.permission.WRITE_EXTERNAL_STORAGE)))
            } else {
                emptyList()
            },
        )
    }

    private fun offerFiles(uris: List<Uri>): Boolean {
        if (host.connectedPc.value == null || host.connectedRoute.value == RouteKind.Relay) return false
        val linkScope = scope ?: return false
        linkScope.launch {
            uris.forEach { uri ->
                if (host.connectedRoute.value == RouteKind.Relay) return@launch host.feedback(NEEDS_LOCAL)
                val offer = try {
                    describe(uri)
                } catch (denied: SecurityException) {
                    return@forEach
                }
                offers[offer.id] = offer
                record(Transfer(offer.name, true, System.currentTimeMillis(), null))
                host.post(FileOffer(offer.id, offer.name, offer.size, offer.mime))
            }
        }
        return true
    }

    private fun serveFile(socket: SSLSocket, output: OutputStream, request: FileGet) {
        val offer = offers.remove(request.id) ?: return
        val file = try {
            context.contentResolver.openInputStream(offer.uri)
        } catch (denied: SecurityException) {
            null
        } ?: return
        socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
        file.use { copyExactly(it, output, offer.size) }
        output.flush()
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
        if (host.connectedRoute.value == RouteKind.Relay) return host.feedback(NEEDS_LOCAL)
        context.startActivity(Intent(context, FilePickActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    fun openReceived(context: Context, transfer: Transfer) {
        transfer.uri?.let { context.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(it)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)) }
    }

    private fun record(transfer: Transfer) {
        val next = (listOf(transfer) + _history.value).take(MAX_HISTORY)
        _history.value = next
        records.edit { putString(HISTORY, DuetJson.encodeToString(next)) }
    }

    private fun describe(uri: Uri): Offer {
        val resolver = context.contentResolver
        val (name, reportedSize) = resolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { cursor ->
            if (!cursor.moveToFirst()) null
            else (cursor.getString(0) ?: uri.lastPathSegment ?: "file") to (if (cursor.isNull(1)) -1L else cursor.getLong(1))
        } ?: ((uri.lastPathSegment ?: "file") to -1L)
        val size = if (reportedSize >= 0) reportedSize else resolver.openInputStream(uri)!!.use { it.skipAll() }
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
            .setContentTitle("Received ${file.name}")
            .setContentText("Saved to Downloads/Duet")
            .setAutoCancel(true)
            .apply { file.uri?.let { setContentIntent(view(it)) } }
            .build(),
        file.uri?.toString() ?: file.name,
    )

    private fun view(uri: Uri) = PendingIntent.getActivity(
        context, 0, Intent(Intent.ACTION_VIEW, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    )

    private class Offer(val id: String, val uri: Uri, val name: String, val size: Long, val mime: String)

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
        private const val ACTION_OFFER_FILES = "com.projectgraphite.duet.OFFER_FILES"
        private const val TRANSFER_TIMEOUT_MILLIS = 30_000
        private const val FILE_ID = 4
        private const val HISTORY = "history"
        private const val MAX_HISTORY = 50
    }
}
