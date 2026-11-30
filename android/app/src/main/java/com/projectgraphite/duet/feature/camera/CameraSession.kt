package com.projectgraphite.duet.feature.camera

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.SurfaceTexture
import android.hardware.camera2.CameraAccessException
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.os.Handler
import android.os.HandlerThread
import android.os.SystemClock
import android.util.Range
import android.util.Size
import android.view.Surface
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_FPS
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_SIDE
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.summary
import com.projectgraphite.duet.core.media.VideoEncoder
import com.projectgraphite.duet.core.media.VideoSize
import com.projectgraphite.duet.core.media.fitVideo
import com.projectgraphite.duet.core.protocol.BitrateControl
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.android.asCoroutineDispatcher
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.serialization.json.JsonObject
import kotlin.coroutines.resume

enum class Opening { Opened, Refused, Unavailable }

class CameraSession(private val context: Context, private val stream: Stream, private var request: CameraRequest, private val scope: CoroutineScope) {
    private val manager = context.getSystemService(CameraManager::class.java)
    private val cameraThread = HandlerThread("duet-camera").apply { start() }
    private val cameraHandler = Handler(cameraThread.looper)
    val dispatcher = cameraHandler.asCoroutineDispatcher()

    private val cameras = buildMap {
        manager.cameraIdList.forEach { id ->
            when (manager.getCameraCharacteristics(id)[CameraCharacteristics.LENS_FACING]) {
                CameraCharacteristics.LENS_FACING_BACK -> putIfAbsent(Facing.Back, id)
                CameraCharacteristics.LENS_FACING_FRONT -> putIfAbsent(Facing.Front, id)
            }
        }
    }

    private var device: CameraDevice? = null
    @Volatile private var encoder: VideoEncoder? = null
    private var renderer: UprightRenderer? = null

    @SuppressLint("MissingPermission")
    suspend fun open(): Opening {
        val facing = request.facing.takeIf { it in cameras } ?: cameras.keys.firstOrNull() ?: return Opening.Unavailable
        request = request.copy(facing = facing)
        return suspendCancellableCoroutine { continuation ->
            try {
                manager.openCamera(cameras.getValue(facing), object : CameraDevice.StateCallback() {
                    override fun onOpened(camera: CameraDevice) {
                        if (!continuation.isActive) return camera.close()
                        device = camera
                        continuation.resume(Opening.Opened)
                    }

                    override fun onDisconnected(camera: CameraDevice) = failed(camera, Opening.Unavailable, "camera disconnected")

                    override fun onError(camera: CameraDevice, error: Int) =
                        failed(camera, if (error == ERROR_CAMERA_DISABLED) Opening.Refused else Opening.Unavailable, "camera error $error")

                    private fun failed(camera: CameraDevice, opening: Opening, cause: String) {
                        camera.close()
                        if (continuation.isActive) continuation.resume(opening) else if (device === camera) lost(cause)
                    }
                }, cameraHandler)
            } catch (failed: CameraAccessException) {
                continuation.resume(if (failed.reason == CameraAccessException.CAMERA_DISABLED) Opening.Refused else Opening.Unavailable)
            }
        }
    }

    suspend fun encode(): Boolean {
        val camera = device ?: return false
        val next = VideoEncoder(stream, ::lost)
        encoder = next
        val size = if (stream.route == RouteKind.Away && maxOf(request.width, request.height) > AWAY_MAX_VIDEO_SIDE) {
            val video = next.capabilities.videoCapabilities!!
            fitVideo(VideoSize(request.width, request.height), AWAY_MAX_VIDEO_SIDE, maxOf(video.widthAlignment, video.heightAlignment))
        } else VideoSize(request.width, request.height)
        val characteristics = manager.getCameraCharacteristics(camera.id)
        val fps = fpsRange(characteristics).last.let { if (stream.route == RouteKind.Away) it.coerceAtMost(AWAY_MAX_VIDEO_FPS) else it }
        val surface = next.configure(size, fps, request.bitrate) ?: return false
        val upright = UprightRenderer(context, size)
        renderer = upright
        upright.start(surface)
        upright.lock(request.orientation)
        stream.ready(CameraReady("h264", size.width, size.height, fps, request.facing, cameras.keys.toList(), rates(characteristics, size)))
        next.start()
        capture(camera, upright)
        return true
    }

    fun watch() = scope.launch {
        while (SystemClock.elapsedRealtime() - encoder!!.lastOutput < STALL_MILLIS) delay(STALL_MILLIS / 5)
        stream.end("camera-lost", "watchdog: no encoder output for ${STALL_MILLIS / 1000} s")
    }

    fun control(type: String, body: JsonObject) {
        when (type) {
            "keyframe" -> encoder?.keyframe()
            "bitrate" -> body.decode<BitrateControl>().value.let { bitrate -> encoder?.bitrate(bitrate) }
            "facing" -> body.decode<FacingControl>().value.let { facing -> scope.launch(dispatcher) { switch(facing) } }
            "orientation" -> renderer?.lock(body.decode<OrientationControl>().value)
        }
    }

    fun close() {
        cameraHandler.post {
            device?.close()
            device = null
            renderer?.release()
            encoder?.release()
            cameraThread.quitSafely()
        }
    }

    private suspend fun switch(facing: Facing) {
        if (facing == request.facing || facing !in cameras) return
        request = request.copy(facing = facing)
        val upright = renderer ?: return
        device?.close()
        device = null
        if (open() != Opening.Opened) return lost("facing switch could not open the $facing camera")
        encoder?.resendConfig()
        encoder?.keyframe()
        capture(device!!, upright)
    }

    private suspend fun capture(camera: CameraDevice, upright: UprightRenderer) {
        val characteristics = manager.getCameraCharacteristics(camera.id)
        val fps = fpsRange(characteristics)
        upright.use(
            nearestSize(upright.output, sizes(characteristics)),
            characteristics[CameraCharacteristics.SENSOR_ORIENTATION]!!,
            characteristics[CameraCharacteristics.LENS_FACING] == CameraCharacteristics.LENS_FACING_FRONT,
        )
        val session = captureSession(camera, upright.input) ?: return lost("capture session could not be configured")
        try {
            session.setRepeatingRequest(
                camera.createCaptureRequest(CameraDevice.TEMPLATE_RECORD).apply {
                    addTarget(upright.input)
                    set(CaptureRequest.CONTROL_AE_TARGET_FPS_RANGE, Range(fps.first, fps.last))
                }.build(),
                null, cameraHandler,
            )
        } catch (closed: CameraAccessException) {
            lost("capture request failed (${closed.summary()})")
        }
    }

    private suspend fun captureSession(camera: CameraDevice, surface: Surface): CameraCaptureSession? = suspendCancellableCoroutine { continuation ->
        try {
            @Suppress("DEPRECATION")
            camera.createCaptureSession(listOf(surface), object : CameraCaptureSession.StateCallback() {
                override fun onConfigured(session: CameraCaptureSession) = continuation.resume(session)

                override fun onConfigureFailed(session: CameraCaptureSession) = continuation.resume(null)
            }, cameraHandler)
        } catch (closed: CameraAccessException) {
            continuation.resume(null)
        }
    }

    private fun sizes(characteristics: CameraCharacteristics) =
        characteristics[CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP]!!.getOutputSizes(SurfaceTexture::class.java).map { VideoSize(it.width, it.height) }

    private fun rates(characteristics: CameraCharacteristics, output: VideoSize): List<Int> {
        val capture = nearestSize(output, sizes(characteristics))
        val map = characteristics[CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP]!!
        return offeredRates(
            characteristics[CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES]!!.map { it.lower..it.upper },
            map.getOutputMinFrameDuration(SurfaceTexture::class.java, Size(capture.width, capture.height)),
        ).filter { stream.route != RouteKind.Away || it <= AWAY_MAX_VIDEO_FPS }
    }

    private fun fpsRange(characteristics: CameraCharacteristics) =
        nearestFpsRange(
            if (stream.route == RouteKind.Away) request.fps.coerceAtMost(AWAY_MAX_VIDEO_FPS) else request.fps,
            characteristics[CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES]!!.map { it.lower..it.upper },
        )

    private fun lost(cause: String) {
        scope.launch { stream.end("camera-lost", cause) }
    }

    private companion object {
        const val STALL_MILLIS = 5_000L
    }
}
