package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.core.RouteKind
import android.content.ComponentName
import android.content.Intent
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import android.util.Log
import com.projectgraphite.duet.core.LinkState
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
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.emitAll
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.flowOf
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.json.JsonObject
import java.util.concurrent.atomic.AtomicBoolean

class ScreenFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val busy = AtomicBoolean()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var current: Stream? = null

    private val _state = MutableStateFlow(ScreenState("idle"))
    val state: StateFlow<ScreenState> = _state.asStateFlow()
    private val controlAsked = MutableStateFlow(false)

    override val streamTypes = setOf("screen")
    override val messageTypes = setOf("screenState")
    override val actions = setOf(STOP_SCREEN, START_SCREEN)
    override val module = Module("screen", "Screen", DuetIcons.screen)
    override val quickActions = listOf(QuickAction("screen", "Show screen", STOP_SCREEN, needsLocal = true) { ActionReceiver.intent(it, START_SCREEN) })

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it.state == "on") Ongoing({ pcName -> "Showing screen on $pcName" }, "Stop screen", STOP_SCREEN) else null
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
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
                screen == "on" -> "On"
                screen == "connecting" -> "Starting…"
                else -> "Ready"
            }
        }
        tile.updateTile()
    }

    override fun stop() {
        scope = null
    }

    override fun connected(route: RouteKind) {
        if (route == RouteKind.Relay) disconnected()
    }

    override fun disconnected() {
        _state.value = ScreenState("idle")
    }

    override fun receive(type: String, body: JsonObject) {
        if (host.connectedRoute.value != RouteKind.Relay) _state.value = body.decode()
    }

    override fun perform(intent: Intent) = request(intent.action == START_SCREEN)

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit {
        val request = body.decode<ScreenStreamRequest>()
        return { serve(it, request) }
    }

    override val settings = screenQualitySettings("screen")

    override val home: Flow<FeatureHome> = combine(
        state, host.status, host.connectedRoute, controlAsked,
        flow<Pair<Boolean, String?>> {
            val control = host.control
            emitAll(if (control == null) flowOf(false to null) else combine(control.active, control.unavailable) { active, unavailable -> active to unavailable })
        },
    ) { screen, link, route, asked, (controlling, unavailable) ->
        FeatureHome(
            card = when {
                link.away -> FeatureCard("Screen", NEEDS_LOCAL)
                screen.state == "on" -> FeatureCard("Screen", if (asked && !controlling) "On · control off" else "On", Tone.Live, listOf(HomeAction("Stop", done = "Stopped") { request(false) }), unavailable?.takeIf { asked })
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
                        null -> unavailable?.takeIf { link.state == LinkState.Connected && route != RouteKind.Bluetooth }
                        "needs-wifi" -> "Needs Wi-Fi on both devices."
                        "declined" -> "Not confirmed on the phone."
                        "timeout" -> "Nobody confirmed in time."
                        else -> "Something failed. Try again."
                    },
                )
            },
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
    }
}

internal fun screenQualitySettings(prefix: String) = listOf(
    pick("$prefix.fps", "Smoothness", choice("auto", "Auto"), choice("auto", "Auto"), choice(30, "30"), choice(60, "60"), choice(90, "90"), choice(120, "120")),
    pick("$prefix.quality", "Quality", choice("balanced", "Balanced"), choice("saver", "Saver"), choice("balanced", "Balanced"), choice("high", "High")),
    pick("$prefix.size", "Sharpness", choice(1920, "1920"), choice(1280, "1280"), choice(1920, "1920"), choice(2560, "2560"), choice("native", "Native")),
)
