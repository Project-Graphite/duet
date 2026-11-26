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
import com.projectgraphite.duet.protocol.Bluetooth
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
import com.projectgraphite.duet.protocol.PairNonce
import com.projectgraphite.duet.protocol.PairRequest
import com.projectgraphite.duet.protocol.PairReveal
import com.projectgraphite.duet.protocol.Paired
import com.projectgraphite.duet.protocol.PairingCode
import com.projectgraphite.duet.protocol.Pong
import com.projectgraphite.duet.protocol.Rejected
import com.projectgraphite.duet.protocol.RingState
import com.projectgraphite.duet.protocol.SESSION_PORT
import com.projectgraphite.duet.protocol.StreamRequest
import com.projectgraphite.duet.protocol.StreamState
import com.projectgraphite.duet.protocol.decode
import com.projectgraphite.duet.protocol.parseMessage
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.DelicateCoroutinesApi
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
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
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.SocketTimeoutException
import java.security.SecureRandom
import java.util.Base64
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Semaphore
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.SSLServerSocket
import javax.net.ssl.SSLSocket

data class StreamStatus(val mode: String = "idle", val error: String? = null, val via: String? = null)

enum class ClipboardSend(val message: String) {
    Sent("Copied to your PC's clipboard"),
    NotConnected(LinkService.NOT_CONNECTED),
    TooLarge("Too much text to send. Share it as a file instead."),
}

data class PendingPairing(val pcId: String, val pcName: String, val code: String) {
    val formattedCode: String get() = code.chunked(3).joinToString(" ")
}

class Link(private val context: Context) {
    val preferences = AppPreferences(context)
    val trust = TrustStore(context)
    val wirelessDebugging = WirelessDebugging(context)
    val bluetooth = BluetoothBridge(context)

    private val _connectedPc = MutableStateFlow<PairedPc?>(null)
    val connectedPc: StateFlow<PairedPc?> = _connectedPc.asStateFlow()

    private val _connectedOverBluetooth = MutableStateFlow(false)
    val connectedOverBluetooth: StateFlow<Boolean> = _connectedOverBluetooth.asStateFlow()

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
        session.get()?.post(RingState(ringing))
    }
    private val unidentified = Semaphore(MAX_UNIDENTIFIED)
    private val unidentifiedPeers = ConcurrentHashMap<InetAddress, Int>()
    private val connections = ConcurrentHashMap.newKeySet<SSLSocket>()
    private val pairingDecision = AtomicReference<CompletableDeferred<Boolean>?>(null)

    private var scope: CoroutineScope? = null
    private var discoverySocket: DatagramSocket? = null
    private var serverSocket: SSLServerSocket? = null
    private var multicastLock: WifiManager.MulticastLock? = null
    private var battery = Battery(0, false)
    @Volatile private var resumeRequested = false
    @Volatile private var pairingQuietUntil = 0L
    @Volatile private var outdatedPcNoticeAt = 0L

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
        bluetooth.start(linkScope, server.localPort)
        linkScope.launch { wirelessDebugging.state.collect { session.get()?.post(it) } }
        linkScope.launch { bluetooth.state.collect { session.get()?.post(Bluetooth(it)) } }
        linkScope.launch {
            combine(stream, connectedOverBluetooth) { status, overBluetooth -> status.mode != "idle" && status.via != "bluetooth" && !overBluetooth }
                .collect { wifiLock.hold(it) }
        }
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
        bluetooth.stop()
        multicastLock?.release()
        wifiLock.hold(false)
        ringer.stop()
        connections.forEach { it.close() }
        pairingDecision.get()?.complete(false)
        _pendingPairing.value = null
        DuetNotifications.cancelPairing(context)
        _connectedPc.value = null
        _connectedOverBluetooth.value = false
        _stream.value = StreamStatus()
    }

    fun disconnect() {
        preferences.setDisconnected(true)
        resumeRequested = false
        session.get()?.let { active ->
            active.post(Disconnect())
            active.finish()
        }
    }

    fun connect() {
        preferences.setDisconnected(false)
        resumeRequested = true
    }

    fun requestStream(mode: String): Boolean = session.get()?.post(StreamRequest(mode)) != null

    fun sendClipboard(text: String): ClipboardSend {
        val line = DuetJson.encodeToString(Clipboard(text))
        if (!fitsOnOneLine(line)) return ClipboardSend.TooLarge
        val active = session.get() ?: return ClipboardSend.NotConnected
        active.enqueue(line)
        return ClipboardSend.Sent
    }

    fun stopRinging() = ringer.stop()

    fun decidePairing(accept: Boolean) {
        pairingDecision.get()?.complete(accept)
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
        if (preferences.mirrorNotifications.value && notification.packageName != context.packageName) session.get()?.post(NotificationRemoved(notification.key))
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

    private suspend fun answerDiscovery(socket: DatagramSocket, port: Int) {
        val buffer = ByteArray(4096)
        while (!socket.isClosed) {
            try {
                val packet = DatagramPacket(buffer, buffer.size)
                socket.receive(packet)
                if (!packet.address.isNearby()) continue
                val (type, body) = parseMessage(String(packet.data, 0, packet.length, Charsets.UTF_8)) ?: continue
                if (type != "discover" || runCatching { body.decode<Discover>() }.getOrNull()?.v != PROTOCOL_VERSION) continue
                val reply = DuetJson.encodeToString(announcement(port)).toByteArray(Charsets.UTF_8)
                socket.send(DatagramPacket(reply, reply.size, packet.socketAddress))
            } catch (failed: IOException) {
                if (!socket.isClosed) delay(RETRY_MILLIS)
            }
        }
    }

    @OptIn(DelicateCoroutinesApi::class)
    private suspend fun acceptSessions(server: SSLServerSocket) {
        while (!server.isClosed) {
            val socket = try {
                server.accept() as SSLSocket
            } catch (failed: IOException) {
                if (!server.isClosed) delay(RETRY_MILLIS)
                continue
            }
            scope?.launch(start = CoroutineStart.ATOMIC) {
                connections += socket
                try {
                    socket.use { handle(it) }
                } finally {
                    connections -= socket
                }
            } ?: socket.close()
        }
    }

    private fun announcement(port: Int) =
        DeviceInfo.announce(context, preferences.deviceId, port, preferences.disconnected.value, resumeRequested)

    private fun SSLSocket.isBridged() = inetAddress.isLoopbackAddress && port in bluetooth.localPorts

    private suspend fun handle(socket: SSLSocket) {
        val peer = socket.inetAddress
        if (!socket.isBridged() && !peer.isNearby()) return
        val input = BufferedInputStream(socket.inputStream)
        val output = BufferedOutputStream(socket.outputStream)
        if (!unidentified.tryAcquire()) return
        try {
            val (type, body, pairing) = try {
                if (unidentifiedPeers.merge(peer, 1, Int::plus)!! > MAX_UNIDENTIFIED_PER_PEER && !peer.isLoopbackAddress) return
                coroutineScope {
                    val deadline = launch {
                        delay(HANDSHAKE_TIMEOUT_MILLIS.toLong())
                        socket.close()
                    }
                    socket.soTimeout = HANDSHAKE_TIMEOUT_MILLIS
                    socket.startHandshake()
                    input.readLineUtf8()?.let(::parseMessage)
                        ?.let { (type, body) -> Triple(type, body, if (type == "pair") reveal(input, output, body.decode()) else null) }
                        .also { deadline.cancel() }
                }
            } finally {
                unidentified.release()
                unidentifiedPeers.computeIfPresent(peer) { _, count -> (count - 1).takeIf { it > 0 } }
            } ?: return
            when (type) {
                "discover" -> if (body.decode<Discover>().v == PROTOCOL_VERSION) output.writeMessage(announcement(socket.localPort))
                "pair" -> if (pairing == null) output.writeMessage(Rejected("malformed")) else pair(socket, input, output, pairing)
                "hello" -> hello(socket, input, output, body.decode())
                "fileGet" -> serveFile(socket, output, body.decode())
                "filePut" -> receiveFile(socket, input, output, body.decode())
            }
        } catch (malformed: SerializationException) {
            output.writeMessage(Rejected("malformed"))
        }
    }

    private fun reveal(input: InputStream, output: OutputStream, request: PairRequest): PendingPairing? {
        if (request.commit == null) {
            if (System.currentTimeMillis() - outdatedPcNoticeAt >= PAIRING_QUIET_MILLIS) {
                outdatedPcNoticeAt = System.currentTimeMillis()
                DuetNotifications.showOutdatedPc(context, request.pcName)
            }
            return null
        }
        val commit = runCatching { Base64.getDecoder().decode(request.commit) }.getOrNull() ?: return null
        val phoneNonce = ByteArray(16).also(random::nextBytes)
        output.writeMessage(PairNonce(Base64.getEncoder().encodeToString(phoneNonce)))
        val pcNonce = generateSequence { input.readLineUtf8() }.map(::parseMessage).firstOrNull { it?.first != "ping" }
            ?.takeIf { (type, _) -> type == "pairReveal" }
            ?.let { (_, body) -> runCatching { Base64.getDecoder().decode(body.decode<PairReveal>().nonce) }.getOrNull() }
            ?.takeIf { PairingCode.revealMatches(commit, it) }
            ?: return null
        return PendingPairing(request.pcId, request.pcName, PairingCode.compute(TlsIdentity.certificate.encoded, pcNonce, phoneNonce))
    }

    private suspend fun pair(socket: SSLSocket, input: InputStream, output: OutputStream, pending: PendingPairing) {
        val decision = CompletableDeferred<Boolean>()
        if (System.currentTimeMillis() < pairingQuietUntil || !pairingDecision.compareAndSet(null, decision)) return output.writeMessage(Rejected("busy"))
        _pendingPairing.value = pending
        DuetNotifications.showPairing(context, pending)
        var accepted: Boolean? = null
        try {
            accepted = coroutineScope {
                socket.soTimeout = PEER_POLL_MILLIS
                val peerWatch = launch {
                    while (true) {
                        ensureActive()
                        try {
                            if (input.read() == -1) break
                        } catch (idle: SocketTimeoutException) {
                            continue
                        }
                    }
                    decision.complete(false)
                }
                withTimeoutOrNull(PAIRING_TIMEOUT_MILLIS) { decision.await() }.also { peerWatch.cancelAndJoin() }
            }
        } finally {
            if (accepted != true) pairingQuietUntil = System.currentTimeMillis() + PAIRING_QUIET_MILLIS
            pairingDecision.set(null)
            if (_pendingPairing.compareAndSet(pending, null)) DuetNotifications.cancelPairing(context)
        }
        when (accepted) {
            null -> output.writeMessage(Rejected("timeout"))
            false -> output.writeMessage(Rejected("declined"))
            true -> {
                val token = ByteArray(32).also(random::nextBytes)
                output.writeMessage(Paired(Base64.getEncoder().encodeToString(token)))
                trust.add(pending.pcId, pending.pcName, token)
                preferences.setDisconnected(false)
                runSession(socket, input, output, pending.pcId)
            }
        }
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
        val overBluetooth = socket.isBridged()
        val active = Session(socket, output, pcId, linkScope)
        resumeRequested = false
        active.post(DeviceInfo.welcome(context, preferences.deviceId))
        active.post(battery)
        session.getAndSet(active)?.close()
        wirelessDebugging.watchServices(!overBluetooth)
        active.post(wirelessDebugging.state.value)
        active.post(Bluetooth(bluetooth.state.value))
        active.post(RingState(ringer.ringing))
        _connectedOverBluetooth.value = overBluetooth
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
                _connectedOverBluetooth.value = false
                _stream.value = StreamStatus()
                wirelessDebugging.watchServices(false)
            }
        }
    }

    private fun onSessionMessage(active: Session, type: String, body: JsonObject): Boolean {
        when (type) {
            "ping" -> active.post(Pong())
            "streamState" -> body.decode<StreamState>().let { _stream.value = StreamStatus(it.mode, it.error, it.via) }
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

    private fun serveFile(socket: SSLSocket, output: OutputStream, request: FileGet) {
        if (!trust.verify(request.pcId, request.token)) return
        val offer = offers.remove(request.id) ?: return
        val file = try {
            context.contentResolver.openInputStream(offer.uri)
        } catch (denied: SecurityException) {
            null
        } ?: return
        socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
        file.use { Downloads.copyExactly(it, output, offer.size) }
        output.flush()
    }

    private fun receiveFile(socket: SSLSocket, input: InputStream, output: OutputStream, request: FilePut) {
        if (!trust.verify(request.pcId, request.token)) return
        socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q &&
            context.checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE) != PackageManager.PERMISSION_GRANTED
        ) {
            Downloads.copyExactly(input, Discard, request.size)
            return output.writeMessage(Rejected("storage-permission"))
        }
        val body = CountingInputStream(input)
        val saved = try {
            Downloads.save(context, request.name, request.mime, request.size, body)
        } catch (failed: IOException) {
            Downloads.copyExactly(input, Discard, request.size - body.count)
            return output.writeMessage(Rejected("save-failed"))
        }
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
        const val PAIRING_QUIET_MILLIS = 10_000L
        const val PEER_POLL_MILLIS = 500
        const val MAX_UNIDENTIFIED = 8
        const val MAX_UNIDENTIFIED_PER_PEER = 2
        const val RETRY_MILLIS = 1_000L
        const val TRANSFER_TIMEOUT_MILLIS = 30_000
    }
}
