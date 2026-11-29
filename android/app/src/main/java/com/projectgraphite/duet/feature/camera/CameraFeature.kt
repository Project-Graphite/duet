package com.projectgraphite.duet.feature.camera

import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.core.RouteKind
import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.os.Build
import android.provider.Settings
import android.util.Log
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickState
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.toggle
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.channels.Channel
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
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import java.util.concurrent.atomic.AtomicBoolean

enum class CameraState { Idle, Permission, Tap, Streaming }

class CameraFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val wake = Channel<Unit>(Channel.CONFLATED)
    private val busy = AtomicBoolean()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var current: Stream? = null
    private val startCamera = Intent(context, CameraStartActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

    private val _state = MutableStateFlow(CameraState.Idle)
    val state: StateFlow<CameraState> = _state.asStateFlow()

    override val streamTypes = setOf("camera")
    override val actions = setOf(STOP_CAMERA)
    override val module = Module("camera", "Camera", DuetIcons.camera)

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it == CameraState.Streaming) Ongoing({ pcName -> "Camera on $pcName" }, "Stop camera", STOP_CAMERA) else null
    }


    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun refresh() {
        wake.trySend(Unit)
    }

    override fun perform(intent: Intent) = endStream()

    private fun endStream() {
        val stream = current ?: return
        scope?.launch { stream.stop("Stop camera on the phone") }
    }

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit {
        val request = body.decode<CameraRequest>()
        return { serve(it, request) }
    }

    override val settings = listOf(
        toggle(ENABLED, "Offer the phone as a camera", Owner.Pc, true),
        pick(FACING, "Which camera", choice("back", "Back"), choice("back", "Back"), choice("front", "Front")),
        pick("camera.orientation", "Orientation", choice("auto", "Auto"), choice("auto", "Auto"), choice("landscape", "Landscape"), choice("portrait", "Portrait")),
        pick("camera.quality", "Quality", choice("balanced", "Balanced"), choice("saver", "Saver"), choice("balanced", "Balanced"), choice("high", "High")),
        pick("camera.fps", "Frame rate", choice(30, "30"), choice(30, "30"), choice(60, "60")),
    )

    override val home: Flow<FeatureHome> = combine(state, host.status, host.connectedRoute, host.settings.values) { camera, link, route, values ->
        val front = values[FACING]?.content == "front"
        val flip = HomeAction(if (front) "Use back" else "Use front", link.unavailable) { host.settings.change(FACING, JsonPrimitive(if (front) "back" else "front")) }
        val offered = values[ENABLED]?.booleanOrNull != false
        FeatureHome(
            card = when {
                link.away -> FeatureCard("Camera", NEEDS_LOCAL)
                camera == CameraState.Streaming -> FeatureCard("Camera", if (front) "In use · front camera" else "In use · back camera", Tone.Live, listOf(HomeAction("Stop", done = "Stopped") { endStream() }, flip))
                camera != CameraState.Idle -> FeatureCard("Camera", "Starting…", Tone.Waiting)
                !offered -> FeatureCard("Camera", "Off", actions = listOf(HomeAction("Turn on", link.unavailable, "Turned on") { host.settings.change(ENABLED, JsonPrimitive(true)) }))
                else -> FeatureCard(
                    "Camera",
                    when {
                        link.state != LinkState.Connected -> "Not connected"
                        else -> "Ready"
                    },
                    actions = listOf(HomeAction("Turn off", link.unavailable, "Turned off") { host.settings.change(ENABLED, JsonPrimitive(false)) }, flip),
                    detail = if (route == RouteKind.Bluetooth) "Needs Wi-Fi to stream." else null,
                )
            },
            quick = listOf(
                Quick(
                    "Camera", DuetIcons.camera,
                    when {
                        link.away -> QuickState.Off
                        camera == CameraState.Streaming -> QuickState.On
                        camera != CameraState.Idle -> QuickState.Busy
                        offered -> QuickState.On
                        else -> QuickState.Off
                    },
                    link.localUnavailable.takeIf { link.away || camera != CameraState.Streaming },
                ) {
                    when {
                        host.connectedRoute.value == RouteKind.Relay -> host.feedback(NEEDS_LOCAL)
                        camera == CameraState.Streaming -> endStream()
                        else -> host.settings.change(ENABLED, JsonPrimitive(!offered))
                    }
                },
            ),
            waiting = if (!link.away && camera == CameraState.Tap) Waiting("Your PC wants to use the camera", HomeAction("Start camera") { context.startActivity(startCamera) }) else null,
            needs = listOf(Need("Camera", "Lets your PC use this phone as a webcam.", listOf(Manifest.permission.CAMERA), onFirstUse = true, wanted = camera == CameraState.Permission)),
        )
    }
    private suspend fun serve(stream: Stream, request: CameraRequest) {
        if (!busy.compareAndSet(false, true)) return stream.reject("busy")
        current = stream
        try {
            coroutineScope {
                val session = CameraSession(context, stream, request, this)
                launch(session.dispatcher) {
                    when (withTimeoutOrNull(START_TIMEOUT_MILLIS) { awaitCamera(stream, session) }) {
                        null -> stream.reject("timeout")
                        Opening.Opened -> {
                            notifications.cancel(REQUEST_ID)
                            if (session.encode()) {
                                _state.value = CameraState.Streaming
                                session.watch()
                            } else {
                                stream.reject("unavailable")
                            }
                        }
                        else -> stream.reject("unavailable")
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
            notifications.cancel(REQUEST_ID)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) host.foreground(ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA, false)
            Log.i(LOG_TAG, "Camera stream torn down after ${_state.value}: camera closed, encoder and renderer released, request notification cleared, camera foreground type dropped")
            _state.value = CameraState.Idle
            current = null
            busy.set(false)
        }
    }

    private suspend fun awaitCamera(stream: Stream, session: CameraSession): Opening {
        host.disclosure.await(stream)
        var trampolined = false
        while (true) {
            if (context.checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
                waitForPerson(stream, CameraState.Permission, "permission", "Allow the camera for your PC", "Tap to open Duet and allow the camera", DuetNotifications.openApp(context))
                continue
            }
            val opening = if (foregroundAllowed()) session.open() else Opening.Refused
            if (opening != Opening.Refused) return opening
            if (Settings.canDrawOverlays(context) && !trampolined) {
                trampolined = true
                wake.tryReceive()
                context.startActivity(startCamera)
                withTimeoutOrNull(TRAMPOLINE_MILLIS) { wake.receive() }
            } else {
                waitForPerson(
                    stream, CameraState.Tap, "tap", "Your PC wants to use the camera", "Tap to start the camera",
                    PendingIntent.getActivity(context, 0, startCamera, PendingIntent.FLAG_IMMUTABLE),
                )
            }
        }
    }

    private suspend fun waitForPerson(stream: Stream, waiting: CameraState, reason: String, title: String, text: String, open: PendingIntent) {
        _state.value = waiting
        stream.pending(reason)
        notifications.show(
            REQUEST_ID,
            NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
                .setSmallIcon(R.drawable.ic_stat_duet)
                .setContentTitle(title)
                .setContentText(text)
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setCategory(NotificationCompat.CATEGORY_STATUS)
                .setContentIntent(open)
                .setAutoCancel(true)
                .setTimeoutAfter(START_TIMEOUT_MILLIS)
                .build(),
        )
        wake.receive()
    }

    private fun foregroundAllowed() = Build.VERSION.SDK_INT < Build.VERSION_CODES.R || try {
        host.foreground(ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA, true)
        true
    } catch (refused: SecurityException) {
        false
    }

    private companion object {
        const val STOP_CAMERA = "com.projectgraphite.duet.STOP_CAMERA"
        const val ENABLED = "camera.enabled"
        const val FACING = "camera.facing"
        const val REQUEST_ID = 1
        const val START_TIMEOUT_MILLIS = 60_000L
        const val TRAMPOLINE_MILLIS = 5_000L
    }
}
