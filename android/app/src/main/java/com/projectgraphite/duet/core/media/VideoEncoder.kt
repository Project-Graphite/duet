package com.projectgraphite.duet.core.media

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.os.SystemClock
import android.view.Surface
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_BITRATE
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.summary
import java.io.IOException

data class VideoSize(val width: Int, val height: Int)

class VideoEncoder(private val stream: Stream, private val lost: (cause: String) -> Unit) {
    private val codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC)
    val capabilities: MediaCodecInfo.CodecCapabilities = codec.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC)
    private val thread = HandlerThread("duet-encoder").apply { start() }
    private val handler = Handler(thread.looper)
    @Volatile private var config: ByteArray? = null
    @Volatile private var released = false
    private var closed = false
    @Volatile var lastOutput = 0L
        private set

    private val output = object : MediaCodec.Callback() {
        override fun onInputBufferAvailable(codec: MediaCodec, index: Int) = Unit

        override fun onOutputBufferAvailable(codec: MediaCodec, index: Int, info: MediaCodec.BufferInfo) {
            if (closed) return
            val payload = ByteArray(info.size).also { codec.getOutputBuffer(index)!!.get(it) }
            codec.releaseOutputBuffer(index, false)
            if (released) return
            lastOutput = SystemClock.elapsedRealtime()
            val codecConfig = info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0
            if (codecConfig) config = payload
            send(
                (if (codecConfig) Stream.CODEC_CONFIG else 0) or (if (info.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME != 0) Stream.KEY_FRAME else 0),
                info.presentationTimeUs, payload,
            )
        }

        override fun onError(codec: MediaCodec, error: MediaCodec.CodecException) {
            if (!closed && !released) lost("encoder error ${error.diagnosticInfo}")
        }

        override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) = Unit
    }

    fun configure(size: VideoSize, fps: Int, bitrate: Int, repeatAfterMicros: Long? = null): Surface? {
        if (!capabilities.videoCapabilities!!.isSizeSupported(size.width, size.height)) return null
        val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, size.width, size.height).apply {
            setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
            setInteger(MediaFormat.KEY_BIT_RATE, targetBitrate(bitrate))
            setInteger(MediaFormat.KEY_FRAME_RATE, fps)
            setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 3600)
            setInteger(MediaFormat.KEY_PRIORITY, 0)
            setInteger(MediaFormat.KEY_OPERATING_RATE, fps)
            setInteger(MediaFormat.KEY_LATENCY, 1)
            if (stream.route == RouteKind.Away) setFloat(MediaFormat.KEY_MAX_FPS_TO_ENCODER, fps.toFloat())
            repeatAfterMicros?.let { setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, it) }
            if (capabilities.encoderCapabilities!!.isBitrateModeSupported(MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR)) {
                setInteger(MediaFormat.KEY_BITRATE_MODE, MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR)
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && capabilities.isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency)) {
                setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
        }
        codec.setCallback(output, handler)
        try {
            codec.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        } catch (rejected: MediaCodec.CodecException) {
            return null
        }
        return codec.createInputSurface()
    }

    fun start() {
        codec.start()
        lastOutput = SystemClock.elapsedRealtime()
    }

    fun keyframe() = whileOpen { codec.setParameters(Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0) }) }

    fun bitrate(value: Int) = whileOpen { codec.setParameters(Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_VIDEO_BITRATE, targetBitrate(value)) }) }

    private fun targetBitrate(value: Int) = if (stream.route == RouteKind.Away) value.coerceAtMost(AWAY_MAX_VIDEO_BITRATE) else value

    fun resendConfig() = whileOpen { config?.let { send(Stream.CODEC_CONFIG, 0, it) } }

    fun release() {
        released = true
        handler.post {
            closed = true
            codec.release()
            thread.quitSafely()
        }
    }

    private fun whileOpen(action: () -> Unit) {
        handler.post {
            if (closed || released) return@post
            try {
                action()
            } catch (failed: IllegalStateException) {
                lost("encoder refused a change: ${failed.message}")
            }
        }
    }

    private fun send(flags: Int, pts: Long, payload: ByteArray) {
        try {
            stream.packet(flags, pts, payload)
        } catch (gone: IOException) {
            stream.close("write error ${gone.summary()}")
        }
    }
}
