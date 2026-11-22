package com.projectgraphite.duet.link

import android.Manifest
import android.app.Notification
import android.content.BroadcastReceiver
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.BatteryManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.OpenableColumns
import android.service.notification.StatusBarNotification
import com.projectgraphite.duet.protocol.Battery
import com.projectgraphite.duet.protocol.Clipboard
import com.projectgraphite.duet.protocol.DISCOVERY_PORT
import com.projectgraphite.duet.protocol.Disconnect
import com.projectgraphite.duet.protocol.Discover
import com.projectgraphite.duet.protocol.DuetJson
import com.projectgraphite.duet.protocol.FileGet
import com.projectgraphite.duet.protocol.FileOffer
import com.projectgraphite.duet.protocol.FilePut
import com.projectgraphite.duet.protocol.FileSaved
import com.projectgraphite.duet.protocol.Hello
import com.projectgraphite.duet.protocol.NotificationPosted
import com.projectgraphite.duet.protocol.NotificationRemoved
import com.projectgraphite.duet.protocol.PROTOCOL_VERSION
import com.projectgraphite.duet.protocol.PairRequest
import com.projectgraphite.duet.protocol.Paired
import com.projectgraphite.duet.protocol.PairingCode
import com.projectgraphite.duet.protocol.Pong
import com.projectgraphite.duet.protocol.Rejected
import com.projectgraphite.duet.protocol.SESSION_PORT
import com.projectgraphite.duet.protocol.StreamRequest
import com.projectgraphite.duet.protocol.StreamState
import com.projectgraphite.duet.protocol.decode
import com.projectgraphite.duet.protocol.parseMessage
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonObject
import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.BindException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetSocketAddress
import java.security.SecureRandom
import java.util.Base64
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.SSLServerSocket
import javax.net.ssl.SSLSocket

data class StreamStatus(val mode: String = "idle", val error: String? = null)

data class PendingPairing(val pcId: String, val pcName: String, val code: String) {
    val formattedCode: String get() = code.chunked(3).joinToString(" ")
}

class Link(private val context: Context) {
    val preferences = AppPreferences(context)
    val trust = TrustStore(context)
    val wirelessDebugging = WirelessDebugging(context)

    private val _connectedPc = MutableStateFlow<PairedPc?>(null)
    val connectedPc: StateFlow<PairedPc?> = _connectedPc.asStateFlow()

    private val _stream = MutableStateFlow(StreamStatus())
    val stream: StateFlow<StreamStatus> = _stream.asStateFlow()

    private val _pendingPairing = MutableStateFlow<PendingPairing?>(null)
    val pendingPairing: StateFlow<PendingPairing?> = _pendingPairing.asStateFlow()

    private val mainHandler = Handler(Looper.getMainLooper())
    private val random = SecureRandom()
    private val session = AtomicReference<Session?>(null)
    private val offers = ConcurrentHashMap<String, Offer>()
    private val wifiLock = StreamWifiLock(context)
    private val ringer = Ringer(context) { ringing ->
        if (ringing) DuetNotifications.showRinging(context) else DuetNotifications.cancelRinging(context)
    }

    private var scope: CoroutineScope? = null
    private var discoverySocket: DatagramSocket? = null
    private var serverSocket: SSLServerSocket? = null
    private var multicastLock: WifiManager.MulticastLock? = null
    private var pairingDecision: CompletableDeferred<Boolean>? = null
    private var battery = Battery(0, false)
    @Volatile private var resumeUntil = 0L

    private val batteryReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, 0) * 100 / intent.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1)
            val charging = intent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0
            val next = Battery(level, charging)
            if (next == battery) return
            battery = next
            session.get()?.post(next)
        }
    }

    val running: Boolean get() = scope != null

    fun start() {
        if (scope != null) return
        val linkScope = CoroutineScope(SupervisorJob() + Dispatchers.IO + CoroutineExceptionHandler { _, error -> if (error !is IOException) throw error })
        scope = linkScope
        multicastLock = context.getSystemService(WifiManager::class.java).createMulticastLock("duet").apply {
            setReferenceCounted(false)
            acquire()
        }
        context.registerReceiver(batteryReceiver, IntentFilter(Intent.ACTION_BATTERY_CHANGED))?.let { batteryReceiver.onReceive(context, it) }
        wirelessDebugging.start()
        val server = openServer()
        serverSocket = server
        val discovery = DatagramSocket(null).apply {
            reuseAddress = true
            broadcast = true
        }
        discoverySocket = discovery
        try {
            discovery.bind(InetSocketAddress(DISCOVERY_PORT))
            linkScope.launch { answerDiscovery(discovery, server.localPort) }
        } catch (taken: BindException) {
            discovery.close()
        }
        linkScope.launch { acceptSessions(server) }
        linkScope.launch { wirelessDebugging.state.collect { session.get()?.post(it) } }
        linkScope.launch { stream.collect { wifiLock.hold(it.mode != "idle") } }
    }

    fun stop() {
        val linkScope = scope ?: return
        scope = null
        session.getAndSet(null)?.close()
        serverSocket?.close()
        discoverySocket?.close()
        linkScope.cancel()
        context.unregisterReceiver(batteryReceiver)
        wirelessDebugging.stop()
        multicastLock?.release()
        wifiLock.hold(false)
        ringer.stop()
        pairingDecision?.complete(false)
        _connectedPc.value = null
        _stream.value = StreamStatus()
    }

    fun disconnect() {
        preferences.setDisconnected(true)
        session.get()?.let { active ->
            active.post(Disconnect())
            active.finish()
        }
    }

    fun connect() {
        preferences.setDisconnected(false)
        resumeUntil = System.currentTimeMillis() + RESUME_WINDOW_MILLIS
    }

    fun requestStream(mode: String): Boolean = session.get()?.post(StreamRequest(mode)) != null

    fun sendClipboard(text: String): Boolean = session.get()?.post(Clipboard(text)) != null

    fun stopRinging() = ringer.stop()

    fun decidePairing(accept: Boolean) {
        pairingDecision?.complete(accept)
    }

    fun forget(pcId: String) {
        trust.remove(pcId)
        session.get()?.takeIf { it.pcId == pcId }?.close()
    }

    fun mirrorPosted(notification: StatusBarNotification) {
        if (!preferences.mirrorNotifications.value || notification.packageName == context.packageName) return
        val flags = notification.notification.flags
        if (notification.isOngoing || flags and Notification.FLAG_GROUP_SUMMARY != 0) return
        val extras = notification.notification.extras
        val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString().orEmpty()
        val text = (extras.getCharSequence(Notification.EXTRA_BIG_TEXT) ?: extras.getCharSequence(Notification.EXTRA_TEXT))?.toString().orEmpty()
        if (title.isBlank() && text.isBlank()) return
        val app = context.packageManager.let { pm ->
            runCatching { pm.getApplicationLabel(pm.getApplicationInfo(notification.packageName, 0)).toString() }.getOrDefault(notification.packageName)
        }
        session.get()?.post(NotificationPosted(notification.key, notification.packageName, app, title, text, notification.postTime))
    }

    fun mirrorRemoved(notification: StatusBarNotification) {
        if (preferences.mirrorNotifications.value) session.get()?.post(NotificationRemoved(notification.key))
    }

    fun offerFiles(uris: List<Uri>): Boolean {
        val active = session.get() ?: return false
        val linkScope = scope ?: return false
        linkScope.launch {
            uris.forEach { uri ->
                val offer = try {
                    describe(uri)
                } catch (denied: SecurityException) {
                    return@forEach
                }
                offers[offer.id] = offer
                active.post(FileOffer(offer.id, offer.name, offer.size, offer.mime))
            }
        }
        return true
    }

    private fun openServer(): SSLServerSocket {
        val factory = TlsIdentity.sslContext.serverSocketFactory
        val socket = try {
            factory.createServerSocket(SESSION_PORT)
        } catch (error: BindException) {
            factory.createServerSocket(0)
        } as SSLServerSocket
        socket.enabledProtocols = socket.supportedProtocols.filter { it == "TLSv1.2" || it == "TLSv1.3" }.toTypedArray()
        return socket
    }

    private fun answerDiscovery(socket: DatagramSocket, port: Int) {
        val buffer = ByteArray(4096)
        while (!socket.isClosed) {
            val packet = DatagramPacket(buffer, buffer.size)
            socket.receive(packet)
            val (type, body) = parseMessage(String(packet.data, 0, packet.length, Charsets.UTF_8)) ?: continue
            if (type != "discover" || runCatching { body.decode<Discover>() }.getOrNull()?.v != PROTOCOL_VERSION) continue
            val announce = DeviceInfo.announce(context, preferences.deviceId, port, preferences.disconnected.value, System.currentTimeMillis() < resumeUntil)
            val reply = DuetJson.encodeToString(announce).toByteArray(Charsets.UTF_8)
            socket.send(DatagramPacket(reply, reply.size, packet.socketAddress))
        }
    }

    private fun acceptSessions(server: SSLServerSocket) {
        while (!server.isClosed) {
            val socket = server.accept() as SSLSocket
            scope?.launch { socket.use { handle(it) } } ?: socket.close()
        }
    }

    private suspend fun handle(socket: SSLSocket) {
        socket.soTimeout = HANDSHAKE_TIMEOUT_MILLIS
        socket.startHandshake()
        val input = BufferedInputStream(socket.inputStream)
        val output = BufferedOutputStream(socket.outputStream)
        val (type, body) = input.readLineUtf8()?.let(::parseMessage) ?: return
        try {
            when (type) {
                "pair" -> pair(socket, input, output, body.decode())
                "hello" -> hello(socket, input, output, body.decode())
                "fileGet" -> serveFile(output, body.decode())
                "filePut" -> receiveFile(input, output, body.decode())
            }
        } catch (malformed: SerializationException) {
            output.writeMessage(Rejected("malformed"))
        }
    }

    private suspend fun pair(socket: SSLSocket, input: InputStream, output: OutputStream, request: PairRequest) {
        val nonce = runCatching { Base64.getDecoder().decode(request.nonce) }.getOrNull() ?: return
        val pending = PendingPairing(request.pcId, request.pcName, PairingCode.compute(TlsIdentity.certificate.encoded, nonce))
        val decision = CompletableDeferred<Boolean>()
        pairingDecision?.complete(false)
        pairingDecision = decision
        _pendingPairing.value = pending
        DuetNotifications.showPairing(context, pending)
        val accepted = withTimeoutOrNull(PAIRING_TIMEOUT_MILLIS) { decision.await() } ?: false
        if (_pendingPairing.compareAndSet(pending, null)) DuetNotifications.cancelPairing(context)
        if (!accepted) {
            output.writeMessage(Rejected("declined"))
            return
        }
        val token = ByteArray(32).also(random::nextBytes)
        trust.add(request.pcId, request.pcName, token)
        output.writeMessage(Paired(Base64.getEncoder().encodeToString(token)))
        runSession(socket, input, output, request.pcId)
    }

    private fun hello(socket: SSLSocket, input: InputStream, output: OutputStream, hello: Hello) {
        val pc = trust.find(hello.pcId)
        when {
            pc == null -> output.writeMessage(Rejected("unknown-pc"))
            !trust.verify(hello.pcId, hello.token) -> output.writeMessage(Rejected("bad-token"))
            preferences.disconnected.value && !hello.resume -> output.writeMessage(Rejected("disconnected"))
            else -> {
                if (hello.resume) preferences.setDisconnected(false)
                if (pc.name != hello.pcName) trust.rename(pc.id, hello.pcName)
                runSession(socket, input, output, pc.id)
            }
        }
    }

    private fun runSession(socket: SSLSocket, input: InputStream, output: OutputStream, pcId: String) {
        val linkScope = scope ?: return
        val active = Session(socket, output, pcId, linkScope)
        active.post(DeviceInfo.welcome(context, preferences.deviceId))
        active.post(battery)
        wirelessDebugging.refresh()
        active.post(wirelessDebugging.state.value)
        session.getAndSet(active)?.close()
        _connectedPc.value = trust.find(pcId)
        socket.soTimeout = SESSION_TIMEOUT_MILLIS
        try {
            while (true) {
                val line = input.readLineUtf8() ?: break
                val (type, body) = parseMessage(line) ?: continue
                val keepOpen = try {
                    onSessionMessage(active, type, body)
                } catch (malformed: SerializationException) {
                    true
                }
                if (!keepOpen) break
            }
        } finally {
            active.close()
            if (session.compareAndSet(active, null)) {
                _connectedPc.value = null
                _stream.value = StreamStatus()
            }
        }
    }

    private fun onSessionMessage(active: Session, type: String, body: JsonObject): Boolean {
        when (type) {
            "ping" -> active.post(Pong())
            "streamState" -> body.decode<StreamState>().let { _stream.value = StreamStatus(it.mode, it.error) }
            "enableWirelessDebugging" -> {
                wirelessDebugging.enable()
                active.post(wirelessDebugging.state.value)
            }
            "ring" -> ringer.start()
            "stopRing" -> ringer.stop()
            "clipboard" -> body.decode<Clipboard>().text.let { text ->
                mainHandler.post { context.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("Duet", text)) }
            }
            "unpair" -> {
                trust.remove(active.pcId)
                return false
            }
            "disconnect" -> {
                preferences.setDisconnected(true)
                return false
            }
        }
        return true
    }

    private fun serveFile(output: OutputStream, request: FileGet) {
        if (!trust.verify(request.pcId, request.token)) return output.writeMessage(Rejected("bad-token"))
        val offer = offers.remove(request.id) ?: return output.writeMessage(Rejected("unknown-file"))
        val file = try {
            context.contentResolver.openInputStream(offer.uri)
        } catch (denied: SecurityException) {
            null
        } ?: return output.writeMessage(Rejected("unreadable"))
        file.use { it.copyTo(output, 64 * 1024) }
        output.flush()
    }

    private fun receiveFile(input: InputStream, output: OutputStream, request: FilePut) {
        if (!trust.verify(request.pcId, request.token)) return output.writeMessage(Rejected("bad-token"))
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q &&
            context.checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE) != PackageManager.PERMISSION_GRANTED
        ) return output.writeMessage(Rejected("storage-permission"))
        val saved = Downloads.save(context, request.name, request.mime, request.size, input)
        output.writeMessage(FileSaved(saved.name))
        DuetNotifications.showReceived(context, saved)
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

    private inline fun <reified T> Session.post(message: T): Unit = enqueue(DuetJson.encodeToString(message))

    private class Offer(val id: String, val uri: Uri, val name: String, val size: Long, val mime: String)

    private class Session(private val socket: SSLSocket, private val output: OutputStream, val pcId: String, scope: CoroutineScope) {
        private val outbox = Channel<String>(Channel.UNLIMITED)

        init {
            scope.launch {
                try {
                    for (line in outbox) {
                        output.write((line + "\n").toByteArray(Charsets.UTF_8))
                        output.flush()
                    }
                } finally {
                    socket.close()
                }
            }
        }

        fun enqueue(line: String) {
            outbox.trySend(line)
        }

        fun finish() {
            outbox.close()
        }

        fun close() {
            outbox.close()
            socket.close()
        }
    }

    private companion object {
        const val HANDSHAKE_TIMEOUT_MILLIS = 15_000
        const val SESSION_TIMEOUT_MILLIS = 30_000
        const val PAIRING_TIMEOUT_MILLIS = 60_000L
        const val RESUME_WINDOW_MILLIS = 60_000L
    }
}
