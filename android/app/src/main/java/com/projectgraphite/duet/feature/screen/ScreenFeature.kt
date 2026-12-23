package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.Waiting
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.os.Build
import android.provider.Settings
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import android.util.Log
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickState
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.Shortcut
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.emitAll
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.flowOf
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.contentOrNull

const val SCREEN_METHOD = "screen.method"
const val SCREEN_METHOD_DUET = "duet"
const val SCREEN_METHOD_SCRCPY = "scrcpy"

class ScreenFeature(private val host: FeatureHost, private val sendGrants: () -> Unit) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val wireless = WirelessSettingsOwner.of(context)
    private val turn = Mutex()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var current: Stream? = null
    @Volatile private var wirelessJob: Job? = null

    private val _state = MutableStateFlow(ScreenState("idle"))
    val state: StateFlow<ScreenState> = _state.asStateFlow()
    private val controlAsked = MutableStateFlow(false)
    private val needsNetworkAllow = MutableStateFlow(false)

    override val streamTypes = setOf("screen")
    override val messageTypes = setOf("screenState", "wirelessDebugging")
    override val actions = setOf(STOP_SCREEN, START_SCREEN)
    override val module = Module("screen", context.getString(R.string.screen_title))
    override val quickActions = listOf(QuickAction("screen", context.getString(R.string.screen_show), STOP_SCREEN) { ActionReceiver.intent(it, START_SCREEN) })
    override val shortcuts = listOf(Shortcut("screen", context.getString(R.string.screen_show), START_SCREEN))

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it.state == "on") Ongoing({ pcName -> context.getString(if (it.via == SCREEN_METHOD_SCRCPY) R.string.screen_ongoing_scrcpy else R.string.screen_ongoing, pcName) }, context.getString(R.string.screen_stop), STOP_SCREEN) else null
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        wireless.restoreIfNeeded()
        scope.launch {
            combine(host.status, state) { _, _ -> }
                .collect { TileService.requestListeningState(context, ComponentName(context, ScreenTileService::class.java)) }
        }
    }

    fun onTileClick() {
        if (host.status.value.state == LinkState.Connected) request(state.value.state == "idle")
    }

    fun showOn(tile: Tile) {
        val link = host.status.value
        val connected = link.state == LinkState.Connected
        val screen = state.value.state
        tile.state = when {
            !connected -> Tile.STATE_UNAVAILABLE
            screen == "idle" -> Tile.STATE_INACTIVE
            else -> Tile.STATE_ACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = when {
                !connected -> link.label.resolve(context)
                screen == "on" -> context.getString(if (state.value.via == SCREEN_METHOD_SCRCPY) R.string.screen_showing_scrcpy else R.string.screen_on)
                screen == "connecting" -> context.getString(R.string.screen_starting)
                else -> context.getString(R.string.screen_ready)
            }
        }
        tile.updateTile()
    }

    override fun stop() {
        wirelessJob?.cancel()
        wirelessJob = null
        wireless.restoreIfNeeded()
        needsNetworkAllow.value = false
        notifications.cancel(NETWORK_ALLOW_ID)
        scope = null
    }

    override fun connected(route: RouteKind) {
        scope?.let { wireless.sessionConnected(host.connectedPc.value?.id, route, it) }
    }

    override fun moved(route: RouteKind) = connected(route)

    override fun disconnected() {
        _state.value = ScreenState("idle")
        needsNetworkAllow.value = false
        notifications.cancel(NETWORK_ALLOW_ID)
        wirelessJob?.cancel()
        wirelessJob = null
        scope?.let { wireless.sessionEnded(it) } ?: wireless.restoreIfNeeded()
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "screenState" -> {
                val next = body.decode<ScreenState>()
                _state.value = next
                if (next.state == "idle") wireless.onScreenIdle()
                if (next.state == "on") {
                    needsNetworkAllow.value = false
                    notifications.cancel(NETWORK_ALLOW_ID)
                }
            }
            "wirelessDebugging" -> handleWirelessDebugging(body.decode())
        }
    }

    private fun handleWirelessDebugging(request: WirelessDebuggingRequest) {
        val pc = host.connectedPc.value ?: return
        val linkScope = scope ?: return
        val sessionEpoch = wireless.currentEpoch
        if (!request.on) {
            wirelessJob?.cancel()
            wirelessJob = null
            wireless.release(MIRROR_HOLDER)
            needsNetworkAllow.value = false
            notifications.cancel(NETWORK_ALLOW_ID)
            Log.i(LOG_TAG, "Wireless debugging restored on PC request")
            return
        }
        wirelessJob?.cancel()
        wirelessJob = linkScope.launch {
            val onWifi = host.connectedRoute.value == RouteKind.WiFi
            when (val result = wireless.enable(MIRROR_HOLDER, pc.id, sessionEpoch, onWifi, linkScope)) {
                is WirelessResult.Ready -> {
                    needsNetworkAllow.value = false
                    notifications.cancel(NETWORK_ALLOW_ID)
                    Log.i(LOG_TAG, "Wireless debugging ready on port ${result.port}")
                    if (wireless.isCurrent(sessionEpoch)) host.post(WirelessDebuggingState(true, port = result.port, id = request.id))
                }
                is WirelessResult.Failed -> {
                    if (result.error == "network-not-allowed") {
                        needsNetworkAllow.value = true
                        showNetworkAllowNotification()
                    }
                    if (wireless.isCurrent(sessionEpoch)) host.post(WirelessDebuggingState(false, error = result.error, id = request.id))
                }
            }
        }
    }

    private fun showNetworkAllowNotification() {
        notifications.show(
            NETWORK_ALLOW_ID,
            NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
                .setSmallIcon(R.drawable.ic_stat_duet)
                .setContentTitle(context.getString(R.string.screen_allow_title))
                .setContentText(context.getString(R.string.screen_allow_text))
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setCategory(NotificationCompat.CATEGORY_STATUS)
                .setContentIntent(DuetNotifications.openPage(context, "feature:screen"))
                .setAutoCancel(true)
                .build(),
        )
    }

    override fun perform(intent: Intent) = request(intent.action == START_SCREEN)

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit {
        val request = body.decode<ScreenStreamRequest>()
        return { serve(it, request) }
    }

    override val settings = listOf(
        pick(
            SCREEN_METHOD, context.getString(R.string.screen_method), choice(SCREEN_METHOD_DUET, context.getString(R.string.screen_method_duet)),
            choice(SCREEN_METHOD_DUET, context.getString(R.string.screen_method_duet)), choice(SCREEN_METHOD_SCRCPY, context.getString(R.string.screen_method_scrcpy)),
        ),
    ) + screenQualitySettings(context, "screen")

    private data class ScreenInputs(val screen: ScreenState, val link: LinkStatus, val route: RouteKind?, val asked: Boolean)

    override val home: Flow<FeatureHome> = combine(
        combine(state, host.status, host.connectedRoute, controlAsked, ::ScreenInputs),
        flow<Pair<Boolean, String?>> {
            val control = host.control
            emitAll(if (control == null) flowOf(false to null) else combine(control.active, control.unavailable) { active, unavailable -> active to unavailable })
        },
        combine(host.settings.values, host.settings.advertised) { values, advertised -> SCREEN_METHOD in advertised && values[SCREEN_METHOD]?.contentOrNull == SCREEN_METHOD_SCRCPY }.distinctUntilChanged(),
        needsNetworkAllow,
    ) { inputs, (controlling, unavailable), usingScrcpy, networkAllow ->
        val screen = inputs.screen
        val link = inputs.link
        val route = inputs.route
        val asked = inputs.asked
        FeatureHome(
            card = when {
                screen.state == "on" -> FeatureCard(
                    context.getString(R.string.screen_title),
                    context.getString(if (screen.via == SCREEN_METHOD_SCRCPY) R.string.screen_showing_scrcpy else if (asked && !controlling) R.string.screen_on_control_off else R.string.screen_on),
                    Tone.Live,
                    listOf(HomeAction(context.getString(R.string.screen_stop), done = context.getString(R.string.screen_stopped)) { request(false) }),
                    if (screen.via == SCREEN_METHOD_SCRCPY) null else unavailable?.takeIf { asked },
                )
                screen.state == "connecting" -> FeatureCard(context.getString(R.string.screen_title), context.getString(R.string.screen_starting), Tone.Waiting, listOf(HomeAction(context.getString(R.string.screen_cancel)) { request(false) }))
                else -> FeatureCard(
                    context.getString(R.string.screen_title),
                    context.getString(
                        when {
                            screen.error != null -> R.string.screen_didnt_start
                            link.state != LinkState.Connected -> R.string.screen_not_connected
                            route == RouteKind.Bluetooth -> R.string.screen_needs_wifi
                            else -> R.string.screen_ready
                        },
                    ),
                    if (screen.error != null) Tone.Trouble else Tone.Calm,
                    listOf(HomeAction(context.getString(R.string.screen_show), link.unavailable?.resolve(context) ?: if (route == RouteKind.Bluetooth) context.getString(R.string.screen_needs_wifi) else null, context.getString(R.string.screen_starting)) { request(true) }),
                    when (screen.error) {
                        null -> if (usingScrcpy) null else unavailable?.takeIf { link.state == LinkState.Connected && route != RouteKind.Bluetooth }
                        "needs-wifi" -> context.getString(R.string.screen_error_needs_wifi)
                        "needs-extras" -> context.getString(R.string.screen_error_needs_extras)
                        "network-not-allowed" -> context.getString(R.string.screen_error_network_not_allowed)
                        "not-authorised" -> context.getString(R.string.screen_error_not_authorised)
                        "declined" -> context.getString(R.string.screen_error_declined)
                        "timeout" -> context.getString(R.string.screen_error_timeout)
                        else -> context.getString(R.string.screen_error_failed)
                    },
                )
            },
            waiting = if (networkAllow) {
                Waiting(
                    context.getString(R.string.screen_allow_network_once),
                    HomeAction(context.getString(R.string.screen_developer_options)) {
                        needsNetworkAllow.value = false
                        notifications.cancel(NETWORK_ALLOW_ID)
                        scope?.let { wireless.approveNetwork(it) }
                        val intent = Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                        if (intent.resolveActivity(context.packageManager) != null) context.startActivity(intent)
                        else context.startActivity(Intent(Settings.ACTION_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                    },
                )
            } else null,
            quick = listOf(
                Quick(
                    context.getString(R.string.screen_show), DuetIcons.screen,
                    when (screen.state) {
                        "on" -> QuickState.On
                        "connecting" -> QuickState.Busy
                        else -> QuickState.Off
                    },
                    when {
                        screen.state == "on" -> null
                        route == RouteKind.Bluetooth -> context.getString(R.string.screen_needs_wifi)
                        else -> link.unavailable?.resolve(context)
                    },
                ) { request(screen.state != "on" && screen.state != "connecting") },
            ),
        )
    }

    fun request(on: Boolean) {
        if (!on) current?.let { stream -> scope?.launch { stream.stop("Stop screen on the phone") } }
        host.post(ScreenRequest(on))
    }

    private suspend fun serve(stream: Stream, request: ScreenStreamRequest) {
        withTimeoutOrNull(TURN_MILLIS) { turn.lock() } ?: return stream.reject("busy")
        current = stream
        controlAsked.value = request.control
        val control = ScreenControl(host.control, request.control)
        try {
            coroutineScope {
                val session = ScreenSession(context, stream, request, this, host.capture, control)
                control.prepare()
                launch {
                    val granted = withTimeoutOrNull(START_TIMEOUT_MILLIS) {
                        host.disclosure.await(stream)
                        host.capture.acquire(this@ScreenFeature, context.getString(R.string.screen_capture_request), stream::pending) { session.lost("Android stopped the screen capture") } != null
                    }
                    when (granted) {
                        null -> stream.reject("timeout")
                        false -> stream.reject("declined")
                        true -> {
                            val lent = async { control.begin() }
                            if (!session.prepare()) return@launch stream.reject("unavailable")
                            val soon = withTimeoutOrNull(CONTROL_MILLIS) { lent.await() }
                            if (soon == null) launch { if (!lent.await()) sendGrants() }
                            session.start(soon ?: true)
                            session.keepAlive()
                        }
                    }
                }
                try {
                    stream.controls(session::control)
                } finally {
                    coroutineContext.cancelChildren()
                    session.close()
                }
            }
        } finally {
            host.capture.release(this)
            Log.i(LOG_TAG, "Screen stream torn down: encoder released, virtual display detached, capture released${if (control.end()) ", control ended" else ""}")
            current = null
            controlAsked.value = false
            turn.unlock()
        }
    }

    private companion object {
        const val STOP_SCREEN = "com.projectgraphite.duet.STOP_SCREEN"
        const val START_SCREEN = "com.projectgraphite.duet.START_SCREEN"
        const val START_TIMEOUT_MILLIS = 60_000L
        const val CONTROL_MILLIS = 2_000L
        const val TURN_MILLIS = 2_000L
        const val NETWORK_ALLOW_ID = 1
        const val MIRROR_HOLDER = "mirror"
    }
}

internal fun screenQualitySettings(context: Context, prefix: String) = listOf(
    pick(
        "$prefix.fps", context.getString(R.string.screen_smoothness), choice("auto", context.getString(R.string.screen_auto)),
        choice("auto", context.getString(R.string.screen_auto)), choice(30, "30"), choice(60, "60"), choice(90, "90"), choice(120, "120"),
    ),
    pick(
        "$prefix.size", context.getString(R.string.screen_sharpness), choice(1920, "1920"),
        choice(1280, "1280"), choice(1920, "1920"), choice(2560, "2560"), choice("native", context.getString(R.string.screen_native)),
    ),
    pick(
        "$prefix.quality", context.getString(R.string.screen_quality), choice("balanced", context.getString(R.string.screen_quality_balanced)),
        choice("saver", context.getString(R.string.screen_quality_saver)), choice("balanced", context.getString(R.string.screen_quality_balanced)), choice("high", context.getString(R.string.screen_quality_high)),
    ),
)
