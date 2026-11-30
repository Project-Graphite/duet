package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.Waiting
import android.content.ComponentName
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
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.contentOrNull
import java.util.concurrent.atomic.AtomicBoolean

const val SCREEN_METHOD = "screen.method"
const val SCREEN_METHOD_DUET = "duet"
const val SCREEN_METHOD_SCRCPY = "scrcpy"

class ScreenFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val wireless = WirelessSettingsOwner.of(context)
    private val busy = AtomicBoolean()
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
    override val module = Module("screen", "Screen", DuetIcons.screen)
    override val quickActions = listOf(QuickAction("screen", "Show screen", STOP_SCREEN, needsLocal = true) { ActionReceiver.intent(it, START_SCREEN) })

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it.state == "on") Ongoing({ pcName -> if (it.via == SCREEN_METHOD_SCRCPY) "Showing screen on $pcName with scrcpy" else "Showing screen on $pcName" }, "Stop screen", STOP_SCREEN) else null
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
            !connected || link.away -> Tile.STATE_UNAVAILABLE
            screen == "idle" -> Tile.STATE_INACTIVE
            else -> Tile.STATE_ACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = when {
                link.away -> NEEDS_LOCAL
                !connected -> link.label
                screen == "on" -> if (state.value.via == SCREEN_METHOD_SCRCPY) "Showing with scrcpy" else "On"
                screen == "connecting" -> "Starting…"
                else -> "Ready"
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
        if (route == RouteKind.Relay) disconnected()
    }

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
            "screenState" -> if (host.connectedRoute.value != RouteKind.Relay) {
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
                .setContentTitle("Allow wireless debugging on this Wi-Fi")
                .setContentText("Turn on Wireless debugging in Developer options once to allow this network")
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setCategory(NotificationCompat.CATEGORY_STATUS)
                .setContentIntent(DuetNotifications.openPage(context, "module:screen"))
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
        pick(SCREEN_METHOD, "Show screen with", choice(SCREEN_METHOD_DUET, "Duet"), choice(SCREEN_METHOD_DUET, "Duet"), choice(SCREEN_METHOD_SCRCPY, "scrcpy over Wi-Fi")),
    ) + screenQualitySettings("screen")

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
                link.away -> FeatureCard("Screen", NEEDS_LOCAL)
                screen.state == "on" -> FeatureCard(
                    "Screen",
                    if (screen.via == SCREEN_METHOD_SCRCPY) "Showing with scrcpy" else if (asked && !controlling) "On · control off" else "On",
                    Tone.Live,
                    listOf(HomeAction("Stop", done = "Stopped") { request(false) }),
                    if (screen.via == SCREEN_METHOD_SCRCPY) null else unavailable?.takeIf { asked },
                )
                screen.state == "connecting" -> FeatureCard("Screen", "Starting…", Tone.Waiting, listOf(HomeAction("Cancel") { request(false) }))
                else -> FeatureCard(
                    "Screen",
                    when {
                        screen.error != null -> "Didn't start"
                        link.state != LinkState.Connected -> "Not connected"
                        route == RouteKind.Bluetooth -> "Needs Wi-Fi"
                        else -> "Ready"
                    },
                    if (screen.error != null) Tone.Trouble else Tone.Calm,
                    listOf(HomeAction("Show screen", link.unavailable ?: if (route == RouteKind.Bluetooth) "Needs Wi-Fi" else null, "Starting…") { request(true) }),
                    when (screen.error) {
                        null -> if (usingScrcpy) null else unavailable?.takeIf { link.state == LinkState.Connected && route != RouteKind.Bluetooth }
                        "needs-wifi" -> "Needs Wi-Fi on both devices."
                        "needs-extras" -> "Set up Hands-free extras on your PC first."
                        "network-not-allowed" -> "Turn on Wireless debugging in Developer options once to allow this Wi-Fi network."
                        "not-authorised" -> "Connect the USB cable once to allow this PC."
                        "declined" -> "Not confirmed on the phone."
                        "timeout" -> "Nobody confirmed in time."
                        else -> "Something failed. Try again."
                    },
                )
            },
            waiting = if (networkAllow) {
                Waiting(
                    "Allow wireless debugging on this Wi-Fi network once",
                    HomeAction("Developer options") {
                        needsNetworkAllow.value = false
                        notifications.cancel(NETWORK_ALLOW_ID)
                        val intent = Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                        if (intent.resolveActivity(context.packageManager) != null) context.startActivity(intent)
                        else context.startActivity(Intent(Settings.ACTION_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                    },
                )
            } else null,
            quick = listOf(
                Quick(
                    "Show screen", DuetIcons.screen,
                    when (screen.state.takeUnless { link.away }) {
                        "on" -> QuickState.On
                        "connecting" -> QuickState.Busy
                        else -> QuickState.Off
                    },
                    when {
                        link.away -> NEEDS_LOCAL
                        screen.state == "on" -> null
                        route == RouteKind.Bluetooth -> "Needs Wi-Fi"
                        else -> link.unavailable
                    },
                ) { request(screen.state != "on" && screen.state != "connecting") },
            ),
        )
    }

    fun request(on: Boolean) {
        if (host.connectedRoute.value == RouteKind.Relay) return host.feedback(NEEDS_LOCAL)
        if (!on) current?.let { stream -> scope?.launch { stream.stop("Stop screen on the phone") } }
        host.post(ScreenRequest(on))
    }

    private suspend fun serve(stream: Stream, request: ScreenStreamRequest) {
        if (!busy.compareAndSet(false, true)) return stream.reject("busy")
        current = stream
        controlAsked.value = request.control
        val control = ScreenControl(host.control, request.control)
        try {
            coroutineScope {
                val session = ScreenSession(context, stream, request, this, host.capture, control)
                launch {
                    val granted = withTimeoutOrNull(START_TIMEOUT_MILLIS) {
                        host.disclosure.await(stream)
                        host.capture.acquire(this@ScreenFeature, "Your PC wants to show your screen", stream::pending) { session.lost("Android stopped the screen capture") } != null
                    }
                    when (granted) {
                        null -> stream.reject("timeout")
                        false -> stream.reject("declined")
                        true -> if (!session.start(control.begin())) stream.reject("unavailable")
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
            busy.set(false)
        }
    }

    private companion object {
        const val STOP_SCREEN = "com.projectgraphite.duet.STOP_SCREEN"
        const val START_SCREEN = "com.projectgraphite.duet.START_SCREEN"
        const val START_TIMEOUT_MILLIS = 60_000L
        const val NETWORK_ALLOW_ID = 1
        const val MIRROR_HOLDER = "mirror"
    }
}

internal fun screenQualitySettings(prefix: String) = listOf(
    pick("$prefix.fps", "Smoothness", choice("auto", "Auto"), choice("auto", "Auto"), choice(30, "30"), choice(60, "60"), choice(90, "90"), choice(120, "120")),
    pick("$prefix.quality", "Quality", choice("balanced", "Balanced"), choice("saver", "Saver"), choice("balanced", "Balanced"), choice("high", "High")),
    pick("$prefix.size", "Sharpness", choice(1920, "1920"), choice(1280, "1280"), choice(1920, "1920"), choice(2560, "2560"), choice("native", "Native")),
)
