package com.projectgraphite.duet.core.link

import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.content.pm.ShortcutInfo
import android.content.pm.ShortcutManager
import android.content.Intent
import android.graphics.drawable.Icon
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.wifi.WifiManager
import android.util.Log
import android.widget.Toast
import androidx.core.content.ContextCompat
import androidx.core.content.edit
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.AppPreferences
import com.projectgraphite.duet.core.FeatureChoice
import com.projectgraphite.duet.core.Composition
import com.projectgraphite.duet.core.Connection
import com.projectgraphite.duet.core.Control
import com.projectgraphite.duet.core.DisconnectedOn
import com.projectgraphite.duet.core.Disclosure
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureSelection
import com.projectgraphite.duet.core.entryPoints
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.LinkFacts
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.NEARBY_PERMISSIONS
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.SetSetting
import com.projectgraphite.duet.core.SharedSettings
import com.projectgraphite.duet.core.TlsIdentity
import com.projectgraphite.duet.core.TrustStore
import com.projectgraphite.duet.core.linkStatus
import com.projectgraphite.duet.core.toggle
import com.projectgraphite.duet.ui.ShareActivity
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.flow.map
import kotlinx.serialization.json.contentOrNull
import com.projectgraphite.duet.core.capture.ScreenCapture
import com.projectgraphite.duet.core.protocol.Bluetooth
import com.projectgraphite.duet.core.protocol.BluetoothState
import com.projectgraphite.duet.core.protocol.Credentials
import com.projectgraphite.duet.core.protocol.DISCOVERY_PORT
import com.projectgraphite.duet.core.protocol.Disconnect
import com.projectgraphite.duet.core.protocol.Discover
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.Hello
import com.projectgraphite.duet.core.protocol.MessageRegistry
import com.projectgraphite.duet.core.protocol.PROTOCOL_VERSION
import com.projectgraphite.duet.core.protocol.Pace
import com.projectgraphite.duet.core.protocol.Pong
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.Unpaired
import com.projectgraphite.duet.core.protocol.SESSION_PORT
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.DelicateCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.shareIn
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.joinAll
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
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
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Semaphore
import javax.net.ssl.SSLServerSocket
import javax.net.ssl.SSLSocket

const val NOTIFICATION_BUTTON = "notification.quickAction"

internal const val AWAY_MODE = "link.away"
private val AWAY_RETRY_MILLIS = listOf(5_000L, 15_000L, 30_000L, 60_000L, 300_000L)

internal fun awayAllowed(onMetered: Boolean, metered: Boolean) = onMetered || !metered

internal fun awayRetryDelay(attempt: Int) = AWAY_RETRY_MILLIS[attempt.coerceAtMost(AWAY_RETRY_MILLIS.lastIndex)]

internal fun awayRetryDelay(attempt: Int, metered: Boolean) =
    if (metered && attempt >= AWAY_RETRY_MILLIS.lastIndex) 900_000L else awayRetryDelay(attempt)

internal fun transferRefusal(
    route: RouteKind, pipeMatchesSession: Boolean, activeRoute: RouteKind?,
    disconnected: Boolean, sessionPc: String?, pcId: String,
): String? = when {
    wrongAwayRoute(route, pipeMatchesSession, activeRoute) -> "needs-stream-route"
    else -> sessionRefusal(disconnected, sessionPc, pcId)
}

private fun sessionRefusal(disconnected: Boolean, sessionPc: String?, pcId: String): String? = when {
    disconnected -> "disconnected"
    sessionPc != pcId -> "no-session"
    else -> null
}

private fun wrongAwayRoute(route: RouteKind, pipeMatchesSession: Boolean, activeRoute: RouteKind?) =
    if (route == RouteKind.Away) !pipeMatchesSession else activeRoute == RouteKind.Away

internal fun streamAdmission(
    route: RouteKind, sessionBound: Boolean, pipeMatchesSession: Boolean, activeRoute: RouteKind?,
    disconnected: Boolean, sessionPc: String?, pcId: String,
): String? = when {
    sessionBound && route == RouteKind.Bluetooth -> "needs-stream-route"
    wrongAwayRoute(route, pipeMatchesSession, activeRoute) -> if (sessionBound) "needs-stream-route" else "needs-wifi"
    route == RouteKind.Bluetooth -> "needs-wifi"
    else -> sessionRefusal(disconnected, sessionPc, pcId)
}

internal fun disconnectRefusal(disconnected: Boolean, byPc: Boolean, route: RouteKind, resume: Boolean): String? = when {
    !disconnected -> null
    route == RouteKind.Away -> "disconnected".takeUnless { byPc && resume }
    else -> "disconnected".takeUnless { resume }
}

internal fun Network.awayAddresses(host: String) = getAllByName(host).filter(InetAddress::awayDialable).toTypedArray()

internal fun awayOpeningRefusal(type: String) = "needs-local".takeIf { type == "pair" || type == "discover" }

internal fun awayPipeRefusal(route: RouteKind, type: String, known: Boolean, wanted: Boolean): String? = when {
    route != RouteKind.Away -> "needs-stream-route"
    type == "appUpdateGet" -> "needs-local"
    !known -> "unsupported"
    !wanted -> "unavailable"
    else -> null
}

class Link(
    override val context: Context,
    compose: (FeatureHost) -> Composition,
) : FeatureHost {
    override val preferences = AppPreferences(context)
    val trust = TrustStore(context)
    val bluetooth = BluetoothBridge(context)
    private val awayBridge = AwayBridge()
    internal val away = AwayChoices(context)
    val pairing = Pairing(context, trust)
    private val localNetworks = LocalNetworks(context)
    private val wifiLock = StreamWifiLock(context)

    private val _connectedPc = MutableStateFlow<PairedPc?>(null)
    override val connectedPc: StateFlow<PairedPc?> = _connectedPc.asStateFlow()

    private val _connectedPcApp = MutableStateFlow<String?>(null)
    override val connectedPcApp: StateFlow<String?> = _connectedPcApp.asStateFlow()

    private val _connectedRoute = MutableStateFlow<RouteKind?>(null)
    override val connectedRoute: StateFlow<RouteKind?> = _connectedRoute.asStateFlow()

    private val running = MutableStateFlow(false)
    private val connecting = MutableStateFlow(0)
    private val transfers = MutableStateFlow(0)
    private val reconnecting = MutableStateFlow(false)
    private val nearbyAllowed = MutableStateFlow(nearbyGranted())
    private val disconnectedOnPc = preferences.flag("disconnectedOnPc", false)
    private val settingStore = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
    private val statusScope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private val awayPermitted = combine(preferences.awayOnMetered.state, localNetworks.defaultMetered, ::awayAllowed).stateIn(statusScope, SharingStarted.Eagerly, true)
    private var reconnectWindow: Job? = null
    @Volatile private var tearingDown: Job? = null

    override val settings = SharedSettings({ settingStore.getString(it, null) }, { id, value -> settingStore.edit { putString(id, value) } }, ::send)
    override val disclosure = Disclosure(context, preferences)

    override val capture = ScreenCapture(context) { type, active -> foreground(type, active) }
    override val control: Control? by lazy { features.firstNotNullOfOrNull { it.control } }

    private val session = MutableStateFlow<Session?>(null)
    private val unidentified = Semaphore(MAX_UNIDENTIFIED)
    private val unidentifiedPeers = ConcurrentHashMap<InetAddress, Int>()
    private val connections = ConcurrentHashMap.newKeySet<SSLSocket>()
    private val streams = ConcurrentHashMap<Stream, Session>()
    private val streamOwners = ConcurrentHashMap<Stream, Feature>()
    private val _selection = MutableStateFlow(preferences.features)
    val selection: StateFlow<FeatureSelection> = _selection.asStateFlow()

    private var scope: CoroutineScope? = null
    private var discoverySocket: DatagramSocket? = null
    private var serverSocket: SSLServerSocket? = null
    private var multicastLock: WifiManager.MulticastLock? = null
    @Volatile private var resumeRequested = false
    @Volatile private var foreground: ((Int) -> Unit)? = null
    private var foregroundTypes = 0

    override val status: StateFlow<LinkStatus> = combine(
        combine(running, preferences.stayAvailable.state, trust.pcs, pairing.pendingPairing, connecting) { up, stay, pcs, pending, handshakes ->
            listOf(up, stay, pcs.isNotEmpty(), pending != null, handshakes > 0)
        },
        combine(
            _connectedRoute,
            reconnecting, preferences.disconnected.state, disconnectedOnPc.state,
        ) { transport, dropped, disconnected, byPc ->
            Triple(transport, dropped, if (!disconnected) null else if (byPc) DisconnectedOn.Pc else DisconnectedOn.Phone)
        },
        combine(localNetworks.available, bluetooth.state, bluetooth.pairedWithComputer, nearbyAllowed, away.all) { network, radio, bonded, nearby, choices ->
            listOf(network, radio == BluetoothState.Ready && bonded, nearby, choices.values.any { it.dialEndpoints().isNotEmpty() })
        },
    ) { (up, stay, paired, pending, handshaking), (transport, dropped, disconnectedOn), (network, bluetoothReady, nearby, away) ->
        linkStatus(LinkFacts(up, stay, paired, pending, handshaking, transport, dropped, disconnectedOn, network, bluetoothReady, nearby, away))
    }.stateIn(statusScope, SharingStarted.Eagerly, LinkStatus(LinkState.Stopped))

    private val composition = compose(this)
    val choices = composition.choices
    val features = composition.features.map { it.feature }
    private val sessionStreamFeatures = features.filterIsInstance<SessionStreamFeature>()
    private val registry = MessageRegistry(features)
    val ongoing: Flow<List<Ongoing>> = selected(features.map { it.ongoing }, null).map { it.filterNotNull() }.shared()
    val busy: Flow<Boolean> = combine(ongoing, transfers) { ongoing, transfers -> ongoing.isNotEmpty() || transfers > 0 }
    val quickAction: Flow<QuickAction?> = combine(settings.values, selection) { values, _ ->
        features.filter(::included).flatMap { it.quickActions }.firstOrNull { it.id == values[NOTIFICATION_BUTTON]?.contentOrNull }
    }.distinctUntilChanged().shared()
    val homes: Flow<List<FeatureHome>> = selected(features.map { it.home }, FeatureHome()).shared()

    init {
        check(composition.features.mapNotNull { it.choice }.toSet() == choices.toSet()) { "The choices and the features they cover differ" }
        settings.declare(linkSettings() + features.flatMap { it.settings })
        applyEntryPoints()
        statusScope.launch { trust.pcs.drop(1).collect { applyShortcuts() } }
    }

    private fun <T> Flow<T>.shared() = shareIn(statusScope, SharingStarted.WhileSubscribed(5_000), 1)

    private inline fun <reified T> selected(flows: List<Flow<T>>, off: T): Flow<List<T>> =
        combine(combine(flows) { it.toList() }, selection) { all, _ -> all.mapIndexed { index, value -> if (included(features[index])) value else off } }

    fun choiceOf(feature: Feature): FeatureChoice? = composition.features.first { it.feature === feature }.choice

    fun included(feature: Feature) = _selection.value.includes(choiceOf(feature))

    private fun offered(feature: Feature?) = feature?.takeIf(::included)

    override fun limitedTo(choice: FeatureChoice): FeatureHost = object : FeatureHost by this {
        override fun send(line: String) = _selection.value.includes(choice) && this@Link.send(line)

        override fun feedback(message: String) {
            if (_selection.value.includes(choice)) this@Link.feedback(message)
        }
    }

    fun limit(only: Boolean) = choose(_selection.value.limited(only, choices, System.currentTimeMillis()))

    fun select(choice: FeatureChoice, on: Boolean) = choose(_selection.value.selecting(choice, on, System.currentTimeMillis()))

    private fun choose(next: FeatureSelection) {
        adopt(next)
        session.value?.post(next)
    }

    private fun adopt(received: FeatureSelection): Unit = synchronized(session) {
        val next = _selection.value.newest(received)
        if (next === _selection.value) return
        val before = features.filter(::included)
        preferences.features = next
        _selection.value = next
        applyEntryPoints()
        val linkScope = scope ?: return
        val active = session.value
        val after = features.filter(::included)
        (before - after.toSet()).forEach { left ->
            if (active != null) {
                (left as? SessionStreamFeature)?.sessionChanged(null, false)
                left.disconnected()
            }
            streamOwners.filterValues { it === left }.keys.forEach { stream -> linkScope.launch { stream.stop("feature turned off") } }
            left.stop()
        }
        (after - before.toSet()).forEach { joined ->
            joined.start(linkScope)
            if (active != null) {
                (joined as? SessionStreamFeature)?.sessionChanged(active)
                joined.connected(active.route)
            }
        }
    }

    private fun applyEntryPoints() {
        val packages = context.packageManager
        entryPoints(choices, _selection.value).forEach { (entry, wanted) ->
            val component = ComponentName(context, entry)
            val state = if (wanted) PackageManager.COMPONENT_ENABLED_STATE_DEFAULT else PackageManager.COMPONENT_ENABLED_STATE_DISABLED
            if (packages.getComponentEnabledSetting(component) != state) packages.setComponentEnabledSetting(component, state, PackageManager.DONT_KILL_APP)
        }
        applyShortcuts()
    }

    private fun applyShortcuts() {
        val launcher = context.packageManager.getLaunchIntentForPackage(context.packageName)!!.component
        val shortcuts = context.getSystemService(ShortcutManager::class.java)
        val own = features.filter(::included).flatMap { it.shortcuts }.map { shortcut ->
            ShortcutInfo.Builder(context, shortcut.id)
                .setShortLabel(shortcut.label)
                .setIcon(Icon.createWithResource(context, R.drawable.ic_stat_duet))
                .setIntent(Intent(shortcut.action).setComponent(launcher))
                .build()
        }
        val shares = if (entryPoints(choices, _selection.value)[ShareActivity::class.java] == true) {
            ShareTargets.shortcuts(context, trust.pcs.value, launcher).take((shortcuts.maxShortcutCountPerActivity - own.size).coerceAtLeast(0))
        } else {
            emptyList()
        }
        val wanted = own + shares
        if (shortcuts.dynamicShortcuts.map { it.id to it.shortLabel.toString() }.toSet() != wanted.map { it.id to it.shortLabel.toString() }.toSet()) shortcuts.dynamicShortcuts = wanted
    }

    fun start(foreground: (types: Int) -> Unit) {
        if (scope != null) return
        runBlocking { withTimeoutOrNull(TEARDOWN_MILLIS) { tearingDown?.join() } }
        val linkScope = CoroutineScope(SupervisorJob() + Dispatchers.IO + CoroutineExceptionHandler { _, error -> if (error !is IOException) throw error })
        scope = linkScope
        this.foreground = foreground
        multicastLock = context.getSystemService(WifiManager::class.java).createMulticastLock("duet").apply {
            setReferenceCounted(false)
        }
        features.filter(::included).forEach { it.start(linkScope) }
        val server = openServer()
        serverSocket = server
        val discovery = DatagramSocket(null).apply {
            reuseAddress = true
            broadcast = true
        }
        discoverySocket = discovery
        linkScope.launch {
            try {
                discovery.bind(InetSocketAddress(DISCOVERY_PORT))
            } catch (taken: BindException) {
                return@launch discovery.close()
            }
            answerDiscovery(discovery, server.localPort)
        }
        linkScope.launch { acceptSessions(server) }
        bluetooth.start(linkScope, server.localPort)
        localNetworks.hold()
        running.value = true
        linkScope.launch { bluetooth.state.collect { session.value?.post(Bluetooth(it)) } }
        linkScope.launch {
            combine(localNetworks.available, session) { available, active -> available && active == null }.collect { discovering ->
                multicastLock?.let { lock ->
                    synchronized(lock) {
                        if (discovering && isActive) lock.acquire() else if (lock.isHeld) lock.release()
                    }
                }
            }
        }
        linkScope.launch {
            localNetworks.available.collect { available ->
                if (!available) session.value?.takeIf { it.route == RouteKind.WiFi }?.close("Wi-Fi was lost")
            }
        }
        linkScope.launch { watchAway(server.localPort) }
        linkScope.launch {
            awayPermitted.collect { permitted ->
                if (!permitted) session.value?.takeIf { it.route == RouteKind.Away }?.close("Away is off on mobile data")
            }
        }
    }

    fun stop() {
        val linkScope = scope ?: return
        scope = null
        foreground = null
        running.value = false
        reconnecting.value = false
        session.value?.record("service stop")
        tearingDown = CoroutineScope(Dispatchers.IO).launch {
            val ending = streams.keys.map { stream -> linkScope.launch { stream.stop("service stop") } }
            Log.i(LOG_TAG, "Link stopping with the service: ending ${ending.size} stream(s), then closing the session and every connection")
            withTimeoutOrNull(END_PACKET_MILLIS) { ending.joinAll() }
            closeLogging("the session server") { serverSocket?.close() }
            discoverySocket?.close()
            linkScope.cancel()
            features.filter(::included).forEach { it.stop() }
            closeLogging("the Bluetooth bridge", bluetooth::stop)
            localNetworks.release()
            multicastLock?.let { lock -> synchronized(lock) { if (lock.isHeld) lock.release() } }
            pairing.cancel()
            session.value?.finish()
            connections.forEach { socket -> closeLogging("a connection", socket::close) }
            _connectedPc.value = null
            _connectedPcApp.value = null
            _connectedRoute.value = null
        }
    }

    fun refresh() {
        nearbyAllowed.value = nearbyGranted()
        synchronized(this) { foreground?.invoke(foregroundTypes) }
        features.filter(::included).forEach { it.refresh() }
        bluetooth.refresh()
    }

    fun focused(activity: Context) = features.filter(::included).forEach { it.focused(activity) }

    fun disconnect() {
        disconnectedOnPc.set(false)
        preferences.disconnected.set(true)
        reconnecting.value = false
        resumeRequested = false
        scope?.launch { streams.keys.forEach { it.stop("phone Disconnect") } }
        session.value?.let { active ->
            active.record("phone Disconnect")
            active.post(Disconnect())
            active.finish()
        }
    }

    fun connect() {
        preferences.disconnected.set(false)
        resumeRequested = true
    }

    fun forget(pcId: String) {
        session.value?.takeIf { it.pcId == pcId }?.let { active ->
            active.record("phone forgot this PC")
            active.post(Unpaired())
            active.finish()
        }
        trust.remove(pcId)
        away.remove(pcId)
        stopStreams(pcId, "phone forgot this PC")
    }

    fun setAway(pcId: String, dial: Boolean) {
        away.dial(pcId, dial)
        if (!dial) session.value?.takeIf { it.pcId == pcId }?.post(SetSetting(AWAY_MODE, JsonPrimitive(false)))
    }

    private fun stopStreams(pcId: String, cause: String) {
        val ending = streams.filterValues { it.pcId == pcId }.keys
        scope?.launch { ending.forEach { it.stop(cause) } }
    }

    fun perform(intent: Intent) {
        offered(registry.intentActions[intent.action ?: return])?.perform(intent)
    }

    override fun send(line: String): Boolean = session.value?.enqueue(line) == true

    private val _feedback = MutableSharedFlow<String>(extraBufferCapacity = 4)
    val feedback: SharedFlow<String> = _feedback.asSharedFlow()

    override fun feedback(message: String) {
        if (_feedback.subscriptionCount.value > 0) _feedback.tryEmit(message)
        else ContextCompat.getMainExecutor(context).execute { Toast.makeText(context, message, Toast.LENGTH_LONG).show() }
    }

    @Synchronized
    override fun foreground(type: Int, active: Boolean) {
        val types = if (active) foregroundTypes or type else foregroundTypes and type.inv()
        foreground?.invoke(types)
        foregroundTypes = types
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
        DeviceInfo.announce(context, preferences.deviceId, port, preferences.disconnected.state.value, resumeRequested)

    private suspend fun handle(socket: SSLSocket) {
        val peer = socket.inetAddress
        val pipe = if (peer.isLoopbackAddress) awayBridge.pipe(socket.port) else null
        val route = when {
            pipe != null -> RouteKind.Away
            peer.isLoopbackAddress && socket.port in bluetooth.localPorts -> RouteKind.Bluetooth
            peer.isNearby() -> RouteKind.WiFi
            else -> return
        }
        val input = BufferedInputStream(socket.inputStream)
        val output = BufferedOutputStream(socket.outputStream)
        if (!unidentified.tryAcquire()) return
        try {
            val (type, body, pending) = try {
                if (unidentifiedPeers.merge(peer, 1, Int::plus)!! > MAX_UNIDENTIFIED_PER_PEER && !peer.isLoopbackAddress) return
                coroutineScope {
                    val deadline = launch {
                        delay(HANDSHAKE_TIMEOUT_MILLIS.toLong())
                        socket.close()
                    }
                    socket.soTimeout = HANDSHAKE_TIMEOUT_MILLIS
                    socket.startHandshake()
                    input.readLineUtf8()?.let(::parseMessage)
                        ?.let { (type, body) -> Triple(type, body, if (type == "pair" && route != RouteKind.Away) pairing.reveal(input, output, body.decode()) else null) }
                        .also { deadline.cancel() }
                }
            } finally {
                unidentified.release()
                unidentifiedPeers.computeIfPresent(peer) { _, count -> (count - 1).takeIf { it > 0 } }
            } ?: return
            if (route == RouteKind.Away) {
                awayOpeningRefusal(type)?.let { return output.writeMessage(Rejected(it)) }
                if (type == "hello" && pipe?.type != null) return output.writeMessage(Rejected("needs-local"))
            }
            when (type) {
                "discover" -> if (body.decode<Discover>().v == PROTOCOL_VERSION) output.writeMessage(announcement(socket.localPort))
                "pair" -> when {
                    pending == null -> output.writeMessage(Rejected("malformed"))
                    pairing.pair(socket, input, output, pending) -> {
                        preferences.disconnected.set(false)
                        runSession(socket, input, output, pending.pcId, route)
                    }
                }
                "hello" -> hello(socket, input, output, body.decode(), route, pipe)
                else -> {
                    registry.connections[type]?.let { owner ->
                        val pc = authenticated(body) ?: return
                        val active = session.value
                        val refusal = transferRefusal(
                            route, pipe?.matches(type, pc.id, active) == true,
                            active?.route, preferences.disconnected.state.value, active?.pcId, pc.id,
                        )
                        if (refusal != null) return output.writeMessage(Rejected(refusal))
                        if (!included(owner)) return output.writeMessage(Rejected("unavailable"))
                        if (session.value !== active) return output.writeMessage(Rejected("no-session"))
                        transfers.update { it + 1 }
                        try {
                            owner.serve(type, body)(Connection(socket, input, output, pc, route))
                        } finally {
                            transfers.update { it - 1 }
                        }
                    }
                    registry.streams[type]?.let { owner ->
                        val pc = authenticated(body) ?: return
                        val active = session.value
                        val bound = owner as? SessionStreamFeature
                        val stream = Stream(input, output, socket, receiving = bound != null, route = route)
                        val ended = try {
                            val refusal = streamAdmission(
                                route, bound != null, pipe?.matches(type, pc.id, active) == true,
                                active?.route, preferences.disconnected.state.value, active?.pcId, pc.id,
                            ) ?: "unavailable".takeUnless { included(owner) }
                            if (refusal != null || active == null) {
                                stream.reject(refusal ?: "no-session")
                            } else {
                                streams[stream] = active
                                streamOwners[stream] = owner
                                paceSession(active)
                                socket.tcpNoDelay = true
                                socket.soTimeout = if (bound == null) 0 else sessionTimeout(route)
                                if (route == RouteKind.WiFi) wifiLock.hold(stream, true)
                                if (session.value !== active) stream.reject("no-session")
                                else if (bound != null) bound.stream(active, type, body)(stream)
                                else owner.stream(type, body)(stream)
                            }
                            "PC closed the connection"
                        } catch (failed: IOException) {
                            "connection error ${failed.summary()}"
                        } finally {
                            streams.remove(stream)
                            streamOwners.remove(stream)
                            if (route == RouteKind.WiFi) wifiLock.hold(stream, false)
                            session.value?.let(::paceSession)
                        }
                        Log.i(LOG_TAG, "Stream $type from PC ${pc.id} ended: ${stream.endedBy ?: ended}")
                    }
                }
            }
        } catch (malformed: SerializationException) {
            Log.i(LOG_TAG, "Connection rejected as malformed: its first line is missing a field or has a wrong type")
            output.writeMessage(Rejected("malformed"))
        }
    }

    private fun closeLogging(what: String, close: () -> Unit) {
        try {
            close()
        } catch (failed: IOException) {
            Log.i(LOG_TAG, "Closing $what during service stop failed: ${failed.summary()}")
        }
    }

    private fun authenticated(body: JsonObject): PairedPc? {
        val credentials = body.decode<Credentials>()
        return trust.find(credentials.pcId)?.takeIf { trust.verify(credentials.pcId, credentials.token) }
    }

    private fun hello(socket: SSLSocket, input: InputStream, output: OutputStream, hello: Hello, route: RouteKind, pipe: AwayBridge.Pipe?) {
        val pc = trust.find(hello.pcId)
        connecting.update { it + 1 }
        var handshaking = true
        val ready = {
            if (handshaking) connecting.update { it - 1 }
            handshaking = false
        }
        try {
            when {
                pc == null -> output.writeMessage(Rejected("unknown-pc"))
                !trust.verify(hello.pcId, hello.token) -> output.writeMessage(Rejected("bad-token"))
                route == RouteKind.Away && (pipe?.pcId != pc.id || !away.of(pc.id).dials) -> output.writeMessage(Rejected("needs-local"))
                disconnectRefusal(preferences.disconnected.state.value, disconnectedOnPc.state.value, route, hello.resume) != null -> output.writeMessage(Rejected("disconnected"))
                else -> {
                    if (hello.resume) preferences.disconnected.set(false)
                    if (pc.name != hello.pcName) trust.rename(pc.id, hello.pcName)
                    runSession(socket, input, output, pc.id, route, pipe, ready, hello.app)
                }
            }
        } finally {
            ready()
        }
    }

    private fun runSession(socket: SSLSocket, input: InputStream, output: OutputStream, pcId: String, route: RouteKind, pipe: AwayBridge.Pipe? = null, ready: () -> Unit = { }, pcApp: String = "") {
        val linkScope = scope ?: return
        val active = synchronized(session) {
            val previous = session.value
            if (route == RouteKind.Away && (preferences.disconnected.state.value || previous != null || !away.of(pcId).dials)) {
                return output.writeMessage(Rejected("needs-local"))
            }
            val next = Session(socket, output, pcId, route, linkScope)
            if (pipe != null) pipe.established = true
            resumeRequested = false
            next.post(DeviceInfo.welcome(context, preferences.deviceId))
            next.post(Bluetooth(bluetooth.state.value))
            session.value = next
            sessionStreamFeatures.filter(::included).forEach { it.sessionChanged(next) }
            previous?.close("replaced by a new session")
            previous?.let { outgoing ->
                val ending = streams.ownedBy(outgoing)
                linkScope.launch { ending.forEach { it.stop("replaced by a new session") } }
            }
            reconnectWindow?.cancel()
            reconnecting.value = false
            _connectedRoute.value = route
            _connectedPc.value = trust.find(pcId)
            _connectedPcApp.value = pcApp
            settings.newSession()
            settings.announce()
            next.post(_selection.value)
            features.filter(::included).forEach { it.connected(route) }
            next
        }
        ready()
        active.silenceMillis = sessionTimeout(route)
        paceSession(active)
        var ended = "PC closed the connection"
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
        } catch (silent: SocketTimeoutException) {
            ended = "nothing from the PC for ${active.silenceMillis / 1000} s"
        } catch (failed: IOException) {
            ended = "read error ${failed.summary()}"
        } finally {
            closeLogging("the main session") { active.close(ended) }
            val teardown = synchronized(session) {
                if (session.compareAndSet(active, null)) {
                    val canResume = !preferences.disconnected.state.value && trust.find(pcId) != null
                    sessionStreamFeatures.filter(::included).forEach { it.sessionChanged(null, canResume) }
                    expectBack(pcId)
                    _connectedPc.value = null
                    _connectedPcApp.value = null
                    _connectedRoute.value = null
                    val ending = streams.ownedBy(active)
                    ending.forEach { linkScope.launch { it.stop("session with the PC ended") } }
                    features.filter(::included).forEach { it.disconnected() }
                    "connection closed, connected PC cleared, ${ending.size} stream(s) of this PC told to stop, features told disconnected"
                } else {
                    "connection closed; a newer session had replaced it, so the connected PC, streams and features were left to the newer session"
                }
            }
            Log.i(LOG_TAG, "Session with PC $pcId ended: ${active.endedBy}; $teardown")
        }
    }

    private fun onSessionMessage(active: Session, type: String, body: JsonObject): Boolean {
        if (session.value !== active) return false
        when (type) {
            "awayEndpoints" -> synchronized(session) {
                if (session.value !== active || trust.find(active.pcId) == null) return false
                away.storeEndpoints(active.pcId, body.decode<AwayEndpoints>().endpoints.take(AWAY_MAX_ENDPOINTS))
            }
            "awayPipe" -> openAwayPipe(active, body.decode())
            "ping" -> active.post(Pong())
            "unpair" -> {
                trust.remove(active.pcId)
                away.remove(active.pcId)
                active.record("PC unpaired")
                stopStreams(active.pcId, "PC unpaired")
                return false
            }
            "disconnect" -> {
                disconnectedOnPc.set(true)
                preferences.disconnected.set(true)
                active.record("PC disconnected")
                stopStreams(active.pcId, "PC disconnected")
                return false
            }
            "settings" -> {
                receiveAway(active, body)
                settings.receive(type, body)
            }
            "setSetting" -> settings.receive(type, body)
            "features" -> adopt(body.decode())
            else -> when (val owner = offered(registry.sessionMessages[type])) {
                is SessionStreamFeature -> owner.receive(active, type, body)
                else -> owner?.receive(type, body)
            }
        }
        return true
    }

    private inline fun <reified T> Session.post(message: T): Boolean {
        return enqueue(DuetJson.encodeToString(message))
    }

    private fun expectBack(pcId: String) {
        if (preferences.disconnected.state.value || trust.find(pcId) == null || scope == null) return
        reconnecting.value = true
        reconnectWindow?.cancel()
        reconnectWindow = statusScope.launch {
            delay(RECONNECT_MILLIS)
            reconnecting.value = false
        }
    }

    private fun openAwayPipe(active: Session, request: AwayPipe) {
        if (!AWAY_PIPE_ID.matches(request.id) || session.value !== active) return
        val owner = offered(registry.streams[request.type] ?: registry.connections[request.type])
        val refusal = awayPipeRefusal(
            active.route, request.type, owner != null, owner !is SessionStreamFeature || owner.pipeWanted(active, request.type),
        )
        if (refusal != null) {
            active.post(AwayPipeRefused(request.id, refusal))
            return
        }
        val pc = trust.find(active.pcId) ?: return
        val endpoints = away.of(pc.id).dialEndpoints()
        val network = localNetworks.defaultNetwork.value?.takeIf { awayPermitted.value }
        val port = serverSocket?.localPort
        if (endpoints.isEmpty() || network == null || port == null) {
            active.post(AwayPipeRefused(request.id, "unavailable"))
            return
        }
        active.openPipe(request.id.lowercase(), request.type) {
            if (!awayBridge.bridge(
                    network.socketFactory, network::awayAddresses, endpoints, pc.tokenHash, port,
                    AwayBridge.Pipe(pc.id, request.type, active), request.id,
                )
            ) {
                active.post(AwayPipeRefused(request.id, "unavailable"))
            }
        } ?: active.post(AwayPipeRefused(request.id, "unavailable"))
    }

    private data class AwayTarget(val pc: PairedPc, val endpoints: List<AwayEndpoint>, val network: Network?, val onWifi: Boolean)

    private suspend fun watchAway(port: Int) = coroutineScope {
        val attempts = mutableMapOf<String, Pair<AwayTarget, Job>>()
        val targets = combine(trust.pcs, away.all, localNetworks.defaultNetwork, localNetworks.available, awayPermitted) { pcs, choices, network, onWifi, permitted ->
            pcs.mapNotNull { pc -> choices[pc.id]?.takeIf { it.dials }?.let { AwayTarget(pc, it.dialEndpoints(), network.takeIf { permitted }, onWifi) } }
        }
        combine(targets, session, preferences.disconnected.state, disconnectedOnPc.state) { available, active, disconnected, byPc ->
            when (active?.route) {
                null -> available.filter { (!disconnected || byPc) && it.network != null && it.endpoints.isNotEmpty() } to null
                RouteKind.Away -> available.filter { it.pc.id == active.pcId } to active.pcId
                else -> emptyList<AwayTarget>() to null
            }
        }.collect { (wanted, activePc) ->
            val byId = wanted.associateBy { it.pc.id }
            val obsolete = attempts.filter { (id, attempt) ->
                val next = byId[id]
                next == null || next.pc.tokenHash != attempt.first.pc.tokenHash || (id != activePc && next != attempt.first)
            }
            obsolete.forEach { (id, attempt) ->
                attempts.remove(id)
                attempt.second.cancel()
            }
            obsolete.values.map { it.second }.joinAll()
            wanted.filter { it.pc.id !in attempts && activePc == null }.forEach { target ->
                val network = target.network ?: return@forEach
                attempts[target.pc.id] = target to launch {
                    if (target.onWifi) delay(AWAY_WIFI_DELAY_MILLIS)
                    var retry = 0
                    while (isActive) {
                        if ((!preferences.disconnected.state.value || disconnectedOnPc.state.value) && session.value == null && away.of(target.pc.id).dials) {
                            if (awayBridge.bridge(
                                    network.socketFactory, network::awayAddresses, target.endpoints, target.pc.tokenHash,
                                    port, AwayBridge.Pipe(target.pc.id),
                                )
                            ) retry = 0
                        }
                        delay(awayRetryDelay(retry, !network.isUnmetered()))
                        retry = (retry + 1).coerceAtMost(AWAY_RETRY_MILLIS.lastIndex)
                    }
                }
            }
        }
    }

    private fun Network.isUnmetered() =
        context.getSystemService(ConnectivityManager::class.java).getNetworkCapabilities(this)?.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED) == true

    private fun receiveAway(active: Session, body: JsonObject): Unit = synchronized(session) {
        if (session.value !== active) return@synchronized
        val values = body["values"] as? JsonObject ?: return@synchronized
        val on = (values[AWAY_MODE] as? JsonPrimitive)?.takeIf { !it.isString }?.booleanOrNull ?: return@synchronized
        away.receive(active.pcId, on)
    }

    private fun paceSession(active: Session) {
        if (active.route != RouteKind.WiFi) return
        val idle = streams.isEmpty()
        active.silenceMillis = if (idle) IDLE_SESSION_TIMEOUT_MILLIS else SESSION_TIMEOUT_MILLIS
        active.post(Pace(idle))
    }

    private fun sessionTimeout(route: RouteKind) =
        if (route == RouteKind.Away) AWAY_SESSION_TIMEOUT_MILLIS else SESSION_TIMEOUT_MILLIS

    private fun linkSettings() = listOf(
        toggle("link.stopOnLock", context.getString(R.string.link_setting_stop_on_lock), Owner.Pc, false),
        pick(
            NOTIFICATION_BUTTON, context.getString(R.string.link_setting_notification_button), choice("audio", context.getString(R.string.action_play_phone_audio)),
            choice("audio", context.getString(R.string.action_play_phone_audio)), choice("screen", context.getString(R.string.action_show_phone_screen)), choice("clipboard", context.getString(R.string.action_send_clipboard)), choice("ring", context.getString(R.string.action_ring_pc)), choice("none", context.getString(R.string.link_choice_none)),
            owner = Owner.Phone,
        ),
    )

    private fun nearbyGranted() = NEARBY_PERMISSIONS.all { context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED }

    private companion object {
        const val HANDSHAKE_TIMEOUT_MILLIS = 15_000
        const val SESSION_TIMEOUT_MILLIS = 15_000
        const val IDLE_SESSION_TIMEOUT_MILLIS = 60_000
        const val AWAY_SESSION_TIMEOUT_MILLIS = 105_000
        const val AWAY_WIFI_DELAY_MILLIS = 20_000L
        const val RECONNECT_MILLIS = 45_000L
        const val MAX_UNIDENTIFIED = 8
        const val MAX_UNIDENTIFIED_PER_PEER = 2
        const val RETRY_MILLIS = 1_000L
        const val END_PACKET_MILLIS = 300L
        const val TEARDOWN_MILLIS = 1_000L
    }
}
