package com.projectgraphite.duet.core.media

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.util.Log
import android.view.Surface
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.StreamPacket
import java.io.Closeable
import java.io.IOException
import java.nio.ByteBuffer
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

internal data class AvcLimits(val size: Int, val fps: Int)

internal fun avcLimits(width: Int, height: Int, maxSize: Int, maxFps: Int, bestRate: (Int, Int, Int) -> Int?): AvcLimits? {
    if (minOf(width, height) < 2) return null
    val edge = maxOf(width, height)
    for (size in minOf(edge, maxSize) downTo minOf(edge, 144)) {
        val scale = size.toDouble() / edge
        val w = ((width * scale).toInt() and -2).coerceAtLeast(2)
        val h = ((height * scale).toInt() and -2).coerceAtLeast(2)
        val fps = bestRate(w, h, maxFps)
        if (fps != null) return AvcLimits(size, fps)
    }
    return null
}

internal class AvcDecoders {
    private val codecs = MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos
        .filter { !it.isEncoder && MediaFormat.MIMETYPE_VIDEO_AVC in it.supportedTypes }
        .mapNotNull { info -> info.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC).videoCapabilities?.let { info.name to it } }
        .toMap()

    fun limits(width: Int, height: Int, maxSize: Int, maxFps: Int): AvcLimits? = avcLimits(width, height, maxSize, maxFps) { w, h, rate ->
        codecs.values.mapNotNull { video ->
            if (!video.isSizeSupported(w, h)) return@mapNotNull null
            val range = video.getSupportedFrameRatesFor(w, h)
            minOf(rate, range.upper.toInt()).takeIf { it >= 1 && it >= range.lower }
        }.maxOrNull()
    }

    fun nameFor(width: Int, height: Int, fps: Int): String? = codecs.entries
        .firstOrNull { supports(it.value, width, height, fps) }?.key

    private fun supports(video: MediaCodecInfo.VideoCapabilities, width: Int, height: Int, fps: Int) =
        video.areSizeAndRateSupported(width, height, fps.toDouble())
}

internal interface AvcSink {
    fun configure(sps: ByteArray, pps: ByteArray)
    fun frame(payload: ByteArray, pts: Long, key: Boolean): Boolean
}

internal class VideoDecoder(
    private val name: String,
    private val width: Int,
    private val height: Int,
    private val surface: Surface,
    private val rendered: () -> Unit,
) : AvcSink, Closeable {
    private class Running(val codec: MediaCodec) {
        val inputs = LinkedBlockingQueue<Int>()
        @Volatile var failure: IllegalStateException? = null
    }

    private val callbacks = HandlerThread("Duet video decoder").apply { start() }
    private var running: Running? = null

    override fun configure(sps: ByteArray, pps: ByteArray) {
        release()
        val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height).apply {
            setByteBuffer("csd-0", ByteBuffer.wrap(sps))
            setByteBuffer("csd-1", ByteBuffer.wrap(pps))
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, Stream.MAX_PACKET_BYTES)
        }
        val decoder = MediaCodec.createByCodecName(name)
        try {
            if (Build.VERSION.SDK_INT >= 30 && decoder.codecInfo.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC)
                    .isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency)) {
                format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
            val started = Running(decoder)
            decoder.setCallback(object : MediaCodec.Callback() {
                override fun onInputBufferAvailable(codec: MediaCodec, index: Int) {
                    started.inputs.put(index)
                }

                override fun onOutputBufferAvailable(codec: MediaCodec, index: Int, info: MediaCodec.BufferInfo) {
                    try {
                        codec.releaseOutputBuffer(index, true)
                    } catch (released: IllegalStateException) {
                        started.failure = released
                        return
                    }
                    rendered()
                }

                override fun onError(codec: MediaCodec, error: MediaCodec.CodecException) {
                    started.failure = error
                }

                override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) = Unit
            }, Handler(callbacks.looper))
            decoder.configure(format, surface, null, 0)
            decoder.start()
            running = started
            Log.i(LOG_TAG, "Video decoder configured: $name ${width}x$height")
        } catch (failed: RuntimeException) {
            decoder.release()
            throw failed
        }
    }

    override fun frame(payload: ByteArray, pts: Long, key: Boolean): Boolean {
        val active = checkNotNull(running)
        active.failure?.let { throw it }
        val index = active.inputs.poll(250, TimeUnit.MILLISECONDS) ?: return false
        val buffer = checkNotNull(active.codec.getInputBuffer(index))
        if (payload.size > buffer.remaining()) throw IOException("AVC packet will not fit into the decoder")
        buffer.put(payload)
        active.codec.queueInputBuffer(index, 0, payload.size, pts, if (key) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0)
        return true
    }

    private fun release() {
        running?.codec?.release()
        running = null
    }

    override fun close() {
        release()
        callbacks.quitSafely()
    }
}

internal class AvcPackets(private val sink: AvcSink, private val keyframe: () -> Unit) {
    private var config: ByteArray? = null
    private var recovering = false
    private var awaitingKey = true

    fun accept(packet: StreamPacket) {
        if (packet.flags and Stream.CODEC_CONFIG != 0) {
            if (config?.contentEquals(packet.payload) != true) {
                configure(packet.payload)
                config = packet.payload
                awaitingKey = true
            }
            return
        }
        val previous = config ?: return
        val key = packet.flags and Stream.KEY_FRAME != 0
        if (awaitingKey && !key) return
        val submitted = try {
            sink.frame(packet.payload, packet.pts, key)
        } catch (failed: MediaCodec.CodecException) {
            if (recovering) throw failed
            false
        }
        if (submitted) {
            recovering = false
            awaitingKey = false
        } else {
            if (recovering) throw IOException("AVC decoder could not accept a recovery frame")
            configure(previous)
            recovering = true
            awaitingKey = true
            keyframe()
        }
    }

    private fun configure(payload: ByteArray) {
        var sps: ByteArray? = null
        var pps: ByteArray? = null
        var start = startCode(payload, 0)
        while (start >= 0) {
            val header = start + if (payload[start + 2] == 1.toByte()) 3 else 4
            if (header >= payload.size) break
            val next = startCode(payload, header + 1)
            val end = if (next < 0) payload.size else next
            when (payload[header].toInt() and 31) {
                7 -> sps = byteArrayOf(0, 0, 0, 1) + payload.copyOfRange(header, end)
                8 -> pps = byteArrayOf(0, 0, 0, 1) + payload.copyOfRange(header, end)
            }
            start = next
        }
        if (sps == null || pps == null) throw IOException("AVC config is missing SPS or PPS")
        sink.configure(sps, pps)
    }

    private fun startCode(payload: ByteArray, from: Int): Int {
        for (index in from until payload.size - 2) {
            if (payload[index] != 0.toByte() || payload[index + 1] != 0.toByte()) continue
            if (payload[index + 2] == 1.toByte() ||
                index + 3 < payload.size && payload[index + 2] == 0.toByte() && payload[index + 3] == 1.toByte()
            ) return index
        }
        return -1
    }
}
