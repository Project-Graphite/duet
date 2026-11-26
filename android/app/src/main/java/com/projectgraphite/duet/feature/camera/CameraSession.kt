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
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.os.SystemClock
import android.util.Range
import android.view.Surface
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.summary
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.android.asCoroutineDispatcher
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.serialization.json.JsonObject
import java.io.IOException
import kotlin.coroutines.resume

enum class Opening { Opened, Refused, Unavailable }

class CameraSession(private val context: Context, private val stream: Stream, private var request: CameraRequest, private val scope: CoroutineScope) {
    private val manager = context.getSystemService(CameraManager::class.java)
    private val cameraThread = HandlerThread("duet-camera").apply { start() }
    private val cameraHandler = Handler(cameraThread.looper)
    private val encoderThread = HandlerThread("duet-encoder").apply { start() }
    private val encoderHandler = Handler(encoderThread.looper)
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
    private var codec: MediaCodec? = null
    private var renderer: UprightRenderer? = null
    @Volatile private var config: ByteArray? = null
    @Volatile private var lastOutput = 0L

    private val output = object : MediaCodec.Callback() {
        override fun onInputBufferAvailable(codec: MediaCodec, index: Int) = Unit

        override fun onOutputBufferAvailable(codec: MediaCodec, index: Int, info: MediaCodec.BufferInfo) {
            val payload = ByteArray(info.size).also { codec.getOutputBuffer(index)!!.get(it) }
            codec.releaseOutputBuffer(index, false)
            lastOutput = SystemClock.elapsedRealtime()
            val codecConfig = info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0
            if (codecConfig) config = payload
            send(
                (if (codecConfig) Stream.CODEC_CONFIG else 0) or (if (info.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME != 0) Stream.KEY_FRAME else 0),
                info.presentationTimeUs, payload,
            )
        }

        override fun onError(codec: MediaCodec, error: MediaCodec.CodecException) = lost("encoder error ${error.diagnosticInfo}")

        override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) = Unit
    }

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
        val characteristics = manager.getCameraCharacteristics(camera.id)
        val encoder = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
        val capabilities = encoder.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC)
        val size = VideoSize(request.width, request.height)
        if (!capabilities.videoCapabilities!!.isSizeSupported(size.width, size.height)) {
            encoder.release()
            return false
        }
        val fps = fpsRange(characteristics)
        val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, size.width, size.height).apply {
            setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
            setInteger(MediaFormat.KEY_BIT_RATE, request.bitrate)
            setInteger(MediaFormat.KEY_FRAME_RATE, fps.last)
            setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 3600)
            setInteger(MediaFormat.KEY_PRIORITY, 0)
            if (capabilities.encoderCapabilities!!.isBitrateModeSupported(MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR)) {
                setInteger(MediaFormat.KEY_BITRATE_MODE, MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR)
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && capabilities.isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency)) {
                setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
        }
        encoder.setCallback(output, encoderHandler)
        try {
            encoder.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        } catch (rejected: MediaCodec.CodecException) {
            encoder.release()
            return false
        }
        codec = encoder
        val upright = UprightRenderer(context, size)
        renderer = upright
        upright.start(encoder.createInputSurface())
        stream.ready(CameraReady("h264", size.width, size.height, fps.last, request.facing, cameras.keys.toList()))
        encoder.start()
        capture(camera, upright)
        return true
    }

    fun watch() = scope.launch {
        while (SystemClock.elapsedRealtime() - lastOutput < STALL_MILLIS) delay(STALL_MILLIS / 5)
        stream.end("camera-lost", "watchdog: no encoder output for ${STALL_MILLIS / 1000} s")
    }

    fun control(type: String, body: JsonObject) {
        when (type) {
            "keyframe" -> scope.launch(dispatcher) { keyframe() }
            "bitrate" -> body.decode<BitrateControl>().value.let { bitrate ->
                scope.launch(dispatcher) {
                    request = request.copy(bitrate = bitrate)
                    codec?.setParameters(Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_VIDEO_BITRATE, bitrate) })
                }
            }
            "facing" -> body.decode<FacingControl>().value.let { facing -> scope.launch(dispatcher) { switch(facing) } }
        }
    }

    fun close() {
        cameraHandler.post {
            device?.close()
            device = null
            renderer?.release()
            codec?.let { encoder -> encoderHandler.post(encoder::release) }
            codec = null
            encoderThread.quitSafely()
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
        config?.let { send(Stream.CODEC_CONFIG, 0, it) }
        keyframe()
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
        lastOutput = SystemClock.elapsedRealtime()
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

    private fun fpsRange(characteristics: CameraCharacteristics) =
        nearestFpsRange(request.fps, characteristics[CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES]!!.map { it.lower..it.upper })

    private fun keyframe() {
        codec?.setParameters(Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0) })
    }

    private fun send(flags: Int, pts: Long, payload: ByteArray) {
        try {
            stream.packet(flags, pts, payload)
        } catch (gone: IOException) {
            stream.close("write error ${gone.summary()}")
        }
    }

    private fun lost(cause: String) {
        scope.launch { stream.end("camera-lost", cause) }
    }

    private companion object {
        const val STALL_MILLIS = 5_000L
    }
}
