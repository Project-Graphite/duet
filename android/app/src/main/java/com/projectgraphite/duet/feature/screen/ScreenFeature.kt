package com.projectgraphite.duet.feature.screen

import android.content.Intent
import android.util.Log
import com.projectgraphite.duet.core.CONNECT_FIRST
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.Ongoing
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

    override val streamTypes = setOf("screen")
    override val messageTypes = setOf("screenState")
    override val actions = setOf(STOP_SCREEN)

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it.state == "on") Ongoing({ pcName -> "Showing screen on $pcName" }, "Stop screen", STOP_SCREEN) else null
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun disconnected() {
        _state.value = ScreenState("idle")
    }

    override fun receive(type: String, body: JsonObject) {
        _state.value = body.decode()
    }

    override fun perform(intent: Intent) = request(false)

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit {
        val request = body.decode<ScreenStreamRequest>()
        return { serve(it, request) }
    }

    override val home: Flow<FeatureHome> = combine(state, host.connectedPc, host.connectedOverBluetooth) { screen, pc, overBluetooth ->
        FeatureHome(
            card = FeatureCard(
                title = "Screen",
                status = when {
                    screen.error == "needs-wifi" -> "Showing the screen needs Wi-Fi. Put the phone and the PC on the same Wi-Fi network, then try again."
                    screen.error == "declined" -> "The screen wasn't shared because it wasn't confirmed on this phone. Try again and confirm when Android asks."
                    screen.error == "timeout" -> "Nobody allowed the screen in time. Try again, then confirm on this phone."
                    screen.error != null -> "This phone couldn't show its screen. Try again; if it keeps failing, restart Duet on the phone and the PC."
                    screen.state == "on" -> "Showing on your PC."
                    screen.state == "connecting" -> "Starting on your PC…"
                    else -> "See and use this phone's screen in a window on your PC."
                },
                action = when (screen.state) {
                    "on" -> null
                    "connecting" -> HomeAction("Cancel") { request(false) }
                    else -> HomeAction(
                        "Show screen on PC",
                        when {
                            pc == null -> CONNECT_FIRST
                            overBluetooth -> "Needs Wi-Fi; you're connected over Bluetooth."
                            else -> null
                        },
                    ) { request(true) }
                },
                trouble = screen.error != null,
            ),
        )
    }

    fun request(on: Boolean) {
        if (!on) current?.let { stream -> scope?.launch { stream.stop("Stop screen on the phone") } }
        host.post(ScreenRequest(on))
    }

    private suspend fun serve(stream: Stream, request: ScreenStreamRequest) {
        if (!busy.compareAndSet(false, true)) return stream.reject("busy")
        current = stream
        val control = ScreenControl(host.control, request.control)
        try {
            coroutineScope {
                val session = ScreenSession(context, stream, request, this, host.capture, control)
                launch {
                    val granted = withTimeoutOrNull(START_TIMEOUT_MILLIS) {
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
            busy.set(false)
        }
    }

    private companion object {
        const val STOP_SCREEN = "com.projectgraphite.duet.STOP_SCREEN"
        const val START_TIMEOUT_MILLIS = 60_000L
    }
}
