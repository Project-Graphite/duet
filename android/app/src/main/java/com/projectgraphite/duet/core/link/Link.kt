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
import com.projectgraphite.duet.core.TRANSFER_TIMEOUT_MILLIS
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
import com.projectgraphite.duet.core.protocol.Continue
import com.projectgraphite.duet.core.protocol.Credentials
import com.projectgraphite.duet.core.protocol.DISCOVERY_PORT
import com.projectgraphite.duet.core.protocol.Disconnect
import com.projectgraphite.duet.core.protocol.Ending
import com.projectgraphite.duet.core.protocol.Moving
import com.projectgraphite.duet.core.protocol.Reachable
import com.projectgraphite.duet.core.protocol.Received
import com.projectgraphite.duet.core.protocol.StreamEnd
import com.projectgraphite.duet.core.protocol.StreamOpening
import com.projectgraphite.duet.core.protocol.TransferOpening
import com.projectgraphite.duet.core.protocol.Discover
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.Hello
import com.projectgraphite.duet.core.protocol.MessageRegistry
import com.projectgraphite.duet.core.protocol.PROTOCOL_VERSION
import com.projectgraphite.duet.core.protocol.Pace
import com.projectgraphite.duet.core.protocol.Pong
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.Saver
import com.projectgraphite.duet.core.protocol.Unpaired
import com.projectgraphite.duet.core.protocol.SESSION_PORT
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import com.projectgraphite.duet.core.relay.RelayKeyOffer
import com.projectgraphite.duet.core.relay.RelayKeys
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
import kotlinx.coroutines.flow.filterNotNull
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
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Semaphore
import javax.net.ssl.SSLServerSocket
import javax.net.ssl.SSLSocket

const val NOTIFICATION_BUTTON = "notification.quickAction"

internal const val AWAY_MODE = "link.away"
internal fun awayAllowed(onMetered: Boolean, metered: Boolean) = onMetered || !metered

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
    private val shareEntry: Class<*>,
    compose: (FeatureHost) -> Composition,
) : FeatureHost {
    override val preferences = AppPreferences(context)
    val trust = TrustStore(context)
    override val pairedPcs = trust.pcs
    val bluetooth = BluetoothBridge(context)
    internal val away = AwayChoices(context)
    val pairing = Pairing(context, trust)
    private val localNetworks = LocalNetworks(context)
    val localNetwork = localNetworks.available
    private val streams = Streams(context)

    private val _connectedPc = MutableStateFlow<PairedPc?>(null)
    override val connectedPc: StateFlow<PairedPc?> = _connectedPc.asStateFlow()

    private val _connectedPcApp = MutableStateFlow<String?>(null)
    override val connectedPcApp: StateFlow<String?> = _connectedPcApp.asStateFlow()

    private val _connectedRoute = MutableStateFlow<RouteKind?>(null)
    override val connectedRoute: StateFlow<RouteKind?> = _connectedRoute.asStateFlow()

    private val running = MutableStateFlow(false)
    private val connecting = MutableStateFlow(0)
    private val transfers = MutableStateFlow(emptyMap<SSLSocket, Conversation>())
    private val uploads = Uploads()
    private val reconnecting = MutableStateFlow(false)
    private val switching = MutableStateFlow(false)
    private val nearbyAllowed = MutableStateFlow(nearbyGranted())
    private val disconnectedOnPc = preferences.flag("disconnectedOnPc", false)
    private val settingStore = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
    private val statusScope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private val awayPermitted = combine(preferences.awayOnMetered.state, localNetworks.defaultMetered, ::awayAllowed).stateIn(statusScope, SharingStarted.Eagerly, true)
    private val saver = combine(preferences.saveMobileData.state, localNetworks.defaultMetered, Boolean::and).stateIn(statusScope, SharingStarted.Eagerly, false)
    override val savingData get() = saves(_connectedRoute.value)
    private var reconnectWindow: Job? = null
    private var holding: Job? = null
    @Volatile private var tearingDown: Job? = null

    override val settings = SharedSettings({ settingStore.getString(it, null) }, { id, value -> settingStore.edit { putString(id, value) } }, ::send)
    override val disclosure = Disclosure(context, preferences)

    override val capture = ScreenCapture(context) { type, active -> foreground(type, active) }
    override val control: Control? by lazy { features.firstNotNullOfOrNull { it.control } }

    private val session = MutableStateFlow<Session?>(null)
    private val conversation = MutableStateFlow<Conversation?>(null)
    private val awayDialer = AwayDialer(
        trust, away, localNetworks, awayPermitted, combine(preferences.disconnected.state, disconnectedOnPc.state) { disconnected, byPc -> disconnected && !byPc }, conversation, session,
    )
    private val unidentified = Semaphore(MAX_UNIDENTIFIED)
    private val unidentifiedPeers = ConcurrentHashMap<InetAddress, Int>()
    private val connections = ConcurrentHashMap.newKeySet<SSLSocket>()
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
            combine(_connectedRoute, switching, saver, ::Triple),
            reconnecting, preferences.disconnected.state, disconnectedOnPc.state,
        ) { transport, dropped, disconnected, byPc ->
            Triple(transport, dropped, if (!disconnected) null else if (byPc) DisconnectedOn.Pc else DisconnectedOn.Phone)
        },
        combine(localNetworks.available, bluetooth.state, bluetooth.pairedWithComputer, nearbyAllowed, away.all) { network, radio, bonded, nearby, choices ->
            listOf(network, radio == BluetoothState.Ready && bonded, nearby, choices.values.any { it.reachable })
        },
    ) { (up, stay, paired, pending, handshaking), (transport, dropped, disconnectedOn), (network, bluetoothReady, nearby, away) ->
        linkStatus(LinkFacts(up, stay, paired, pending, handshaking, transport.first, dropped, disconnectedOn, network, bluetoothReady, nearby, away, transport.second, transport.third))
    }.stateIn(statusScope, SharingStarted.Eagerly, LinkStatus(LinkState.Stopped))

    private val composition = compose(this)
    val choices = composition.choices
    val features = composition.features.map { it.feature }
    private val sessionStreamFeatures = features.filterIsInstance<SessionStreamFeature>()
    private val registry = MessageRegistry(features)
    val ongoing: Flow<List<Ongoing>> = selected(features.map { it.ongoing }, null).map { it.filterNotNull() }.shared()
    val busy: Flow<Boolean> = combine(ongoing, transfers) { ongoing, transfers -> ongoing.isNotEmpty() || transfers.isNotEmpty() }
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

    fun select(choice: FeatureChoice, on: Boolean) {
        val before = _selection.value
        val next = before.selecting(choice, on, choices, System.currentTimeMillis())
        choose(if (before.only) next else next.copy(selected = next.selected + composition.olderChoices))
    }

    private fun choose(next: FeatureSelection) {
        adopt(next)
        conversation.value?.post(next)
    }

    private fun adopt(received: FeatureSelection): Unit = synchronized(session) {
        val next = _selection.value.newest(received)
        if (next === _selection.value) return
        val before = features.filter(::included)
        preferences.features = next
        _selection.value = next
        applyEntryPoints()
        val linkScope = scope ?: return
        val active = conversation.value
        val after = features.filter(::included)
        (before - after.toSet()).forEach { left ->
            if (active != null) {
                (left as? SessionStreamFeature)?.sessionChanged(null, false)
                left.disconnected()
            }
            streams.of(left).forEach { stream -> linkScope.launch { stream.stop("feature turned off") } }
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
        val shares = if (entryPoints(choices, _selection.value)[shareEntry] == true) {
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
        linkScope.launch { bluetooth.state.collect { conversation.value?.post(Bluetooth(it)) } }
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
                if (!available) session.value?.takeIf { it.route == RouteKind.WiFi }?.let { lost ->
                    lost.post(Moving())
                    lost.record("Wi-Fi was lost")
                    lost.finish()
                    delay(300)
                    lost.close("Wi-Fi was lost")
                }
            }
        }
        linkScope.launch { awayDialer.watch(server.localPort) }
        linkScope.launch {
            combine(localNetworks.address, session) { address, active -> address?.takeIf { active != null && active.route != RouteKind.WiFi } }
                .distinctUntilChanged().filterNotNull().collect { conversation.value?.post(Reachable(it, server.localPort)) }
        }
        linkScope.launch {
            combine(conversation, _connectedRoute, saver) { active, _, _ -> active to savingData }.distinctUntilChanged().collect { (active, saving) ->
                active?.post(Saver(saving))
                session.value?.takeIf { it.route == RouteKind.Away }?.silenceMillis = sessionTimeout(RouteKind.Away)
            }
        }
        linkScope.launch {
            awayPermitted.collect { permitted ->
                if (!permitted) conversation.value?.takeIf { it.route == RouteKind.Away }?.let { leave(it, "Away is off on mobile data", Ending()) }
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
            val ending = streams.all.map { stream -> linkScope.launch { stream.stop("service stop") } }
            Log.i(LOG_TAG, "Link stopping with the service: ending ${ending.size} stream(s), then closing the session and every connection")
            withTimeoutOrNull(END_PACKET_MILLIS) { ending.joinAll() }
            conversation.value?.let { leave(it, "service stop", Ending()) }
            withTimeoutOrNull(END_PACKET_MILLIS) { session.value?.sent?.join() }
            closeLogging("the session server") { serverSocket?.close() }
            discoverySocket?.close()
            linkScope.cancel()
            features.filter(::included).forEach { it.stop() }
            closeLogging("the Bluetooth bridge", bluetooth::stop)
            localNetworks.release()
            multicastLock?.let { lock -> synchronized(lock) { if (lock.isHeld) lock.release() } }
            pairing.cancel()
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
        awayDialer.nudge()
    }

    fun focused(activity: Context) = features.filter(::included).forEach { it.focused(activity) }

    fun disconnect() {
        disconnectedOnPc.set(false)
        preferences.disconnected.set(true)
        reconnecting.value = false
        resumeRequested = false
        scope?.launch { streams.all.forEach { it.stop("phone Disconnect") } }
        conversation.value?.let { leave(it, "phone Disconnect", Disconnect()) }
    }

    fun connect() {
        preferences.disconnected.set(false)
        resumeRequested = true
    }

    fun forget(pcId: String) {
        conversation.value?.takeIf { it.pcId == pcId }?.let { leave(it, "phone forgot this PC", Unpaired()) }
        trust.remove(pcId)
        away.remove(pcId)
        stopStreams(pcId, "phone forgot this PC")
    }

    fun setAway(pcId: String, dial: Boolean) {
        away.dial(pcId, dial)
        if (!dial) conversation.value?.takeIf { it.pcId == pcId }?.post(SetSetting(AWAY_MODE, JsonPrimitive(false)))
    }

    private fun stopStreams(pcId: String, cause: String) {
        val ending = streams.ofPc(pcId)
        scope?.launch { ending.forEach { it.stop(cause) } }
    }

    fun perform(intent: Intent) {
        offered(registry.intentActions[intent.action ?: return])?.perform(intent)
    }

    override fun send(line: String): Boolean = conversation.value?.enqueue(line) == true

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
        val pipe = if (peer.isLoopbackAddress) awayDialer.pipe(socket.port) else null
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
                        runSession(socket, input, output, Hello(PROTOCOL_VERSION, pending.pcId, pending.pcName, "", handover = pending.handover), route)
                    }
                }
                "hello" -> hello(socket, input, output, body.decode(), route, pipe)
                else -> {
                    registry.connections[type]?.let { owner ->
                        val pc = authenticated(body) ?: return
                        val active = conversation.value
                        val refusal = transferRefusal(
                            route, pipe?.matches(type, pc.id, active?.session) == true,
                            active?.route, preferences.disconnected.state.value, active?.pcId, pc.id,
                        )
                        if (refusal != null) return output.writeMessage(Rejected(refusal))
                        if (!included(owner)) return output.writeMessage(Rejected("unavailable"))
                        if (active == null || conversation.value !== active) return output.writeMessage(Rejected("no-session"))
                        transfers.update { it + (socket to active) }
                        try {
                            serveTransfer(owner, type, body, active, Connection(socket, input, output, pc, route))
                        } finally {
                            transfers.update { it - socket }
                        }
                    }
                    registry.streams[type]?.let { owner ->
                        val pc = authenticated(body) ?: return
                        val opening = body.decode<StreamOpening>()
                        val active = conversation.value
                        val bound = owner as? SessionStreamFeature
                        val refusal = streamAdmission(
                            route, bound != null, pipe?.matches(type, pc.id, active?.session) == true,
                            active?.route, preferences.disconnected.state.value, active?.pcId, pc.id,
                        ) ?: "unavailable".takeUnless { included(owner) }
                        if (refusal != null || active == null) {
                            Log.i(LOG_TAG, "Stream $type from PC ${pc.id} refused: $refusal")
                            return output.writeMessage(Rejected(refusal ?: "no-session"))
                        }
                        socket.tcpNoDelay = true
                        socket.soTimeout = if (bound == null) 0 else sessionTimeout(route)
                        if (opening.rejoin && streams.rejoin(opening.stream ?: return, active, Stream.Wire(input, output, socket, route))) return
                        val stream = Stream(input, output, socket, receiving = bound != null, route = route, id = opening.stream)
                        val ended = try {
                            streams.serve(stream, active, owner) {
                                pace()
                                if (conversation.value !== active) it.reject("no-session")
                                else if (bound != null) bound.stream(active, type, body)(it)
                                else owner.stream(type, body)(it)
                            }
                            "PC closed the connection"
                        } catch (failed: IOException) {
                            "connection error ${failed.summary()}"
                        } finally {
                            pace()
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

    private suspend fun serveTransfer(owner: Feature, type: String, body: JsonObject, active: Conversation, connection: Connection) {
        val opening = body.decode<TransferOpening>()
        val id = opening.transfer ?: return owner.serve(type, body)(
            Connection(connection.socket, connection.input, connection.output, connection.pc, connection.route, opening.from.coerceAtLeast(0)),
        )
        val wire = Stream.Wire(connection.input, connection.output, connection.socket, connection.route)
        if (opening.rejoin) {
            connection.socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
            uploads.find(id, active)?.let { return it.rejoin(wire) }
            connection.output.writeMessage(Continue(0))
        }
        val upload = uploads.open(id, active, wire)
        try {
            owner.serve(type, body)(Connection(connection.socket, upload.input, upload.output, connection.pc, connection.route))
        } finally {
            upload.finish()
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
                    runSession(socket, input, output, hello, route, pipe, ready)
                }
            }
        } finally {
            ready()
        }
    }

    private fun runSession(socket: SSLSocket, input: InputStream, output: OutputStream, hello: Hello, route: RouteKind, pipe: AwayBridge.Pipe? = null, ready: () -> Unit = { }) {
        val linkScope = scope ?: return
        val pcId = hello.pcId
        val next: Session
        val active = synchronized(session) {
            val previous = conversation.value
            val continued = previous?.takeIf { it.continues(hello) }
            if (route == RouteKind.Away && (preferences.disconnected.state.value || previous?.session != null && continued == null || !away.of(pcId).dials)) {
                return output.writeMessage(Rejected("needs-local"))
            }
            next = Session(socket, output, pcId, route, linkScope, pipe?.network, pipe?.relayed == true)
            if (pipe != null) pipe.established = true
            resumeRequested = false
            continued?.also { move(it, next, hello.received) } ?: begin(next, hello, previous)
        }
        ready()
        next.silenceMillis = sessionTimeout(route)
        pace()
        var ended = "PC closed the connection"
        try {
            while (true) {
                val line = input.readLineUtf8() ?: break
                val (type, body) = parseMessage(line) ?: continue
                val keepOpen = synchronized(active) {
                    if (!active.accept(next, type)) return@synchronized false
                    try {
                        onSessionMessage(active, next, type, body)
                    } catch (malformed: SerializationException) {
                        true
                    }
                }
                if (!keepOpen) break
            }
        } catch (silent: SocketTimeoutException) {
            ended = "nothing from the PC for ${next.silenceMillis / 1000} s"
        } catch (failed: IOException) {
            ended = "read error ${failed.summary()}"
        } finally {
            closeLogging("the main session") { next.close(ended) }
            val outcome = synchronized(session) {
                when {
                    conversation.value !== active || active.session !== next -> "the conversation had moved on without it"
                    scope != null && !preferences.disconnected.state.value && trust.find(pcId) != null && active.hold(next) -> {
                        hold(active)
                        "held for another route"
                    }
                    else -> over(active)
                }
            }
            Log.i(LOG_TAG, "Session with PC $pcId ended: ${next.endedBy}; $outcome")
        }
    }

    private fun begin(next: Session, hello: Hello, previous: Conversation?): Conversation {
        val active = Conversation(hello.pcId, if (hello.handover) UUID.randomUUID().toString() else null, next)
        next.post(DeviceInfo.welcome(context, preferences.deviceId).copy(session = active.id))
        active.post(Bluetooth(bluetooth.state.value))
        conversation.value = active
        session.value = next
        sessionStreamFeatures.filter(::included).forEach { it.sessionChanged(active) }
        previous?.let { outgoing ->
            outgoing.session?.close("replaced by a new session")
            val ending = streams.of(outgoing)
            scope?.launch { ending.forEach { it.stop("replaced by a new session") } }
        }
        reconnectWindow?.cancel()
        reconnecting.value = false
        settled()
        _connectedRoute.value = next.route
        _connectedPc.value = trust.find(hello.pcId)
        _connectedPcApp.value = hello.app
        settings.newSession()
        settings.announce()
        active.post(_selection.value)
        features.filter(::included).forEach { it.connected(next.route) }
        return active
    }

    private fun move(active: Conversation, next: Session, confirmed: Long) {
        val left = active.session
        val routed = active.route != next.route
        active.move(next, confirmed) { received ->
            DuetJson.encodeToString(DeviceInfo.welcome(context, preferences.deviceId).copy(session = active.id, resumed = true, received = received))
        }
        session.value = next
        left?.close("moved to ${next.route}")
        val cut = transfers.value.filterValues { it === active }.keys
        scope?.launch { cut.forEach(SSLSocket::close) }
        settled()
        _connectedRoute.value = next.route
        if (routed) features.filter(::included).forEach { it.moved(next.route) }
    }

    private fun hold(active: Conversation) {
        session.value = null
        holding = statusScope.launch {
            delay(SHOW_SWITCHING_MILLIS)
            synchronized(session) { if (waiting(active)) switching.value = true }
            delay(HOLD_MILLIS - SHOW_SWITCHING_MILLIS)
            synchronized(session) { if (waiting(active)) over(active) }
        }
    }

    private fun waiting(active: Conversation) = conversation.value === active && active.session == null

    private fun settled() {
        holding?.cancel()
        switching.value = false
    }

    private inline fun <reified T> leave(active: Conversation, cause: String, farewell: T) {
        active.post(farewell)
        synchronized(session) {
            active.close()
            active.session?.let {
                it.record(cause)
                it.finish()
            } ?: if (waiting(active)) over(active) else Unit
        }
    }

    private fun over(active: Conversation): String {
        conversation.value = null
        session.value = null
        settled()
        val canResume = !preferences.disconnected.state.value && trust.find(active.pcId) != null
        sessionStreamFeatures.filter(::included).forEach { it.sessionChanged(null, canResume) }
        expectBack(active.pcId)
        _connectedPc.value = null
        _connectedPcApp.value = null
        _connectedRoute.value = null
        uploads.over(active)
        val ending = streams.of(active)
        ending.forEach { scope?.launch { it.stop("session with the PC ended") } }
        features.filter(::included).forEach { it.disconnected() }
        return "connection closed, connected PC cleared, ${ending.size} stream(s) of this PC told to stop, features told disconnected"
    }

    private fun onSessionMessage(active: Conversation, current: Session, type: String, body: JsonObject): Boolean {
        when (type) {
            "awayEndpoints" -> synchronized(session) {
                if (conversation.value !== active || trust.find(active.pcId) == null) return false
                val offered = body.decode<AwayEndpoints>()
                val relay = offered.relay?.takeIf { it.valid }
                away.storeEndpoints(active.pcId, offered.endpoints.take(AWAY_MAX_ENDPOINTS), relay)
                if (relay != null) scope?.launch { active.post(RelayKeyOffer(RelayKeys.of(relay).public)) }
            }
            "awayPipe" -> openAwayPipe(active, current, body.decode())
            "ping" -> {
                current.post(Pong())
                active.tell()
            }
            "received" -> active.confirm(body.decode<Received>().count)
            "streamEnd" -> streams.end(body.decode<StreamEnd>().stream)
            "unpair" -> {
                active.close()
                trust.remove(active.pcId)
                away.remove(active.pcId)
                current.record("PC unpaired")
                stopStreams(active.pcId, "PC unpaired")
                return false
            }
            "disconnect" -> {
                active.close()
                disconnectedOnPc.set(true)
                preferences.disconnected.set(true)
                current.record("PC disconnected")
                stopStreams(active.pcId, "PC disconnected")
                return false
            }
            "ending" -> {
                active.close()
                current.record("PC ended the session")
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

    private inline fun <reified T> Conversation.post(message: T): Boolean = enqueue(DuetJson.encodeToString(message))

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

    private fun openAwayPipe(talking: Conversation, active: Session, request: AwayPipe) {
        if (!AWAY_PIPE_ID.matches(request.id)) return
        val owner = offered(registry.streams[request.type] ?: registry.connections[request.type])
        val refusal = awayPipeRefusal(
            active.route, request.type, owner != null, owner !is SessionStreamFeature || owner.pipeWanted(talking, request.type),
        )
        if (refusal != null) {
            active.post(AwayPipeRefused(request.id, refusal))
            return
        }
        val port = serverSocket?.localPort ?: return
        active.openPipe(request.id.lowercase(), request.type) {
            if (!awayDialer.openPipe(active, request, port)) active.post(AwayPipeRefused(request.id, "unavailable"))
        } ?: active.post(AwayPipeRefused(request.id, "unavailable"))
    }

    private fun receiveAway(active: Conversation, body: JsonObject): Unit = synchronized(session) {
        if (conversation.value !== active) return@synchronized
        val values = body["values"] as? JsonObject ?: return@synchronized
        val on = (values[AWAY_MODE] as? JsonPrimitive)?.takeIf { !it.isString }?.booleanOrNull ?: return@synchronized
        away.receive(active.pcId, on)
    }

    private fun pace() {
        val active = session.value?.takeIf { it.route == RouteKind.WiFi } ?: return
        val idle = streams.idle
        active.silenceMillis = if (idle) IDLE_SESSION_TIMEOUT_MILLIS else SESSION_TIMEOUT_MILLIS
        active.post(Pace(idle))
    }

    private fun saves(route: RouteKind?) = route == RouteKind.Away && saver.value

    private fun sessionTimeout(route: RouteKind) = when {
        saves(route) -> SAVING_SESSION_TIMEOUT_MILLIS
        route == RouteKind.Away -> AWAY_SESSION_TIMEOUT_MILLIS
        else -> SESSION_TIMEOUT_MILLIS
    }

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
        const val SAVING_SESSION_TIMEOUT_MILLIS = 210_000
        const val SHOW_SWITCHING_MILLIS = 2_000L
        const val RECONNECT_MILLIS = 45_000L
        const val MAX_UNIDENTIFIED = 8
        const val MAX_UNIDENTIFIED_PER_PEER = 2
        const val RETRY_MILLIS = 1_000L
        const val END_PACKET_MILLIS = 300L
        const val TEARDOWN_MILLIS = 1_000L
    }
}
