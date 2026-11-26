package com.projectgraphite.duet.feature.camera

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
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Waiting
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

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it == CameraState.Streaming) Ongoing({ pcName -> "Camera on $pcName" }, "Stop camera", STOP_CAMERA) else null
    }

    init {
        context.getSystemService(NotificationManager::class.java)
            .createNotificationChannel(NotificationChannel(REQUESTS_CHANNEL, "Camera requests", NotificationManager.IMPORTANCE_HIGH))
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

    override fun perform(intent: Intent) {
        val stream = current ?: return
        scope?.launch { stream.stop("Stop camera on the phone") }
    }

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit {
        val request = body.decode<CameraRequest>()
        return { serve(it, request) }
    }

    override val home: Flow<FeatureHome> = combine(state, host.connectedOverBluetooth) { camera, overBluetooth ->
        FeatureHome(
            card = FeatureCard(
                title = "Camera",
                status = when {
                    camera == CameraState.Streaming -> "Your PC is using the camera."
                    camera == CameraState.Permission -> "Your PC wants the camera. Allow the camera on this phone to start it."
                    camera == CameraState.Tap -> "Your PC wants the camera. Tap Start camera to turn it on."
                    overBluetooth -> "Use this phone as a webcam. Needs Wi-Fi; you're connected over Bluetooth."
                    else -> "Use this phone as a webcam. Start it from Duet on your PC."
                },
            ),
            waiting = if (camera == CameraState.Tap) {
                Waiting("Your PC wants to use the camera", "Android needs a tap on this phone before the camera can start.", HomeAction("Start camera") { context.startActivity(startCamera) })
            } else {
                null
            },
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
            NotificationCompat.Builder(context, REQUESTS_CHANNEL)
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
        const val REQUESTS_CHANNEL = "camera"
        const val REQUEST_ID = 1
        const val START_TIMEOUT_MILLIS = 60_000L
        const val TRAMPOLINE_MILLIS = 5_000L
    }
}
