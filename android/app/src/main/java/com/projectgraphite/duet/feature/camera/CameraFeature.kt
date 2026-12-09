package com.projectgraphite.duet.feature.camera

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
    override val module = Module("camera", context.getString(R.string.camera_title))

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it == CameraState.Streaming) Ongoing({ pcName -> context.getString(R.string.camera_ongoing, pcName) }, context.getString(R.string.camera_stop), STOP_CAMERA) else null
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
        toggle(ENABLED, context.getString(R.string.camera_offer), Owner.Pc, true),
        pick(
            FACING, context.getString(R.string.camera_which), choice("back", context.getString(R.string.camera_back)),
            choice("back", context.getString(R.string.camera_back)), choice("front", context.getString(R.string.camera_front)),
        ),
        pick(
            "camera.orientation", context.getString(R.string.camera_orientation), choice("auto", context.getString(R.string.camera_orientation_auto)),
            choice("auto", context.getString(R.string.camera_orientation_auto)), choice("landscape", context.getString(R.string.camera_landscape)), choice("portrait", context.getString(R.string.camera_portrait)),
        ),
        pick(
            "camera.quality", context.getString(R.string.camera_quality), choice("balanced", context.getString(R.string.camera_quality_balanced)),
            choice("saver", context.getString(R.string.camera_quality_saver)), choice("balanced", context.getString(R.string.camera_quality_balanced)), choice("high", context.getString(R.string.camera_quality_high)),
        ),
        pick("camera.fps", context.getString(R.string.camera_fps), choice(30, "30"), choice(30, "30"), choice(60, "60")),
    )

    override val home: Flow<FeatureHome> = combine(state, host.status, host.connectedRoute, host.settings.values) { camera, link, route, values ->
        val front = values[FACING]?.content == "front"
        val offered = values[ENABLED]?.booleanOrNull != false
        FeatureHome(
            card = when {
                camera == CameraState.Streaming -> FeatureCard(
                    context.getString(R.string.camera_title),
                    context.getString(if (front) R.string.camera_in_use_front else R.string.camera_in_use_back),
                    Tone.Live,
                    listOf(HomeAction(context.getString(R.string.camera_stop_short), done = context.getString(R.string.camera_stopped)) { endStream() }),
                )
                camera != CameraState.Idle -> FeatureCard(context.getString(R.string.camera_title), context.getString(R.string.camera_starting), Tone.Waiting)
                !offered -> FeatureCard(context.getString(R.string.camera_title), context.getString(R.string.camera_off))
                else -> FeatureCard(
                    context.getString(R.string.camera_title),
                    context.getString(if (link.state != LinkState.Connected) R.string.camera_not_connected else R.string.camera_ready),
                    detail = if (route == RouteKind.Bluetooth) context.getString(R.string.camera_needs_wifi) else null,
                )
            },
            waiting = if (camera == CameraState.Tap) Waiting(context.getString(R.string.camera_pc_wants), HomeAction(context.getString(R.string.camera_start)) { context.startActivity(startCamera) }) else null,
            needs = listOf(Need(context.getString(R.string.camera_title), context.getString(R.string.camera_need_why), listOf(Manifest.permission.CAMERA), onFirstUse = true, wanted = camera == CameraState.Permission)),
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
                waitForPerson(stream, CameraState.Permission, "permission", context.getString(R.string.camera_allow_title), context.getString(R.string.camera_allow_text), DuetNotifications.openApp(context))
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
                    stream, CameraState.Tap, "tap", context.getString(R.string.camera_pc_wants), context.getString(R.string.camera_tap_text),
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
