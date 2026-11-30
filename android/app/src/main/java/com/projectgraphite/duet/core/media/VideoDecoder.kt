package com.projectgraphite.duet.core.media

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaCodecList
import android.media.MediaFormat
import android.util.Log
import android.view.Surface
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.StreamPacket
import java.io.Closeable
import java.io.IOException
import java.nio.ByteBuffer
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

internal data class AvcLimits(val size: Int, val fps: Int)

internal class AvcDecoders {
    private val codecs = MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos
        .filter { !it.isEncoder && MediaFormat.MIMETYPE_VIDEO_AVC in it.supportedTypes }
        .mapNotNull { info -> info.getCapabilitiesForType(MediaFormat.MIMETYPE_VIDEO_AVC).videoCapabilities?.let { info.name to it } }
        .toMap()

    fun limits(width: Int, height: Int): AvcLimits? {
        val edge = maxOf(width, height)
        if (minOf(width, height) < 2) return null
        for (size in listOf(edge.coerceIn(144, 8192), 3840, 2560, 1920, 1280, 960, 640, 480, 320, 144).distinct().sortedDescending()) {
            val scale = (size.toDouble() / edge).coerceAtMost(1.0)
            val w = ((width * scale).toInt() and -2).coerceAtLeast(2)
            val h = ((height * scale).toInt() and -2).coerceAtLeast(2)
            val fps = listOf(120, 90, 60, 30, 24, 15, 1).firstOrNull { nameFor(w, h, it) != null }
            if (fps != null) return AvcLimits(size, fps)
        }
        return null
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
    private val audioClock: AudioClock? = null,
    private val rendered: () -> Unit,
) : AvcSink, Closeable {
    private var codec: MediaCodec? = null
    private val info = MediaCodec.BufferInfo()
    private val syncLock = ReentrantLock()
    private val syncClosed = syncLock.newCondition()
    @Volatile private var closed = false

    override fun configure(sps: ByteArray, pps: ByteArray) {
        close()
        closed = false
        val format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height).apply {
            setByteBuffer("csd-0", ByteBuffer.wrap(sps))
            setByteBuffer("csd-1", ByteBuffer.wrap(pps))
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, Stream.MAX_PACKET_BYTES)
        }
        val decoder = MediaCodec.createByCodecName(name)
        try {
            decoder.configure(format, surface, null, 0)
            decoder.start()
            codec = decoder
            Log.i(LOG_TAG, "Video decoder configured: $name ${width}x$height")
        } catch (failed: RuntimeException) {
            decoder.release()
            throw failed
        }
    }

    override fun frame(payload: ByteArray, pts: Long, key: Boolean): Boolean {
        val decoder = checkNotNull(codec)
        drain(decoder, 0)
        val index = decoder.dequeueInputBuffer(8_000)
        if (index < 0) return false
        val buffer = checkNotNull(decoder.getInputBuffer(index))
        if (payload.size > buffer.remaining()) throw IOException("AVC packet will not fit into the decoder")
        buffer.put(payload)
        decoder.queueInputBuffer(index, 0, payload.size, pts, if (key) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0)
        drain(decoder, 5_000)
        return true
    }

    private fun drain(decoder: MediaCodec, timeout: Long) {
        var index = decoder.dequeueOutputBuffer(info, timeout)
        while (index >= 0 || index == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED || index == MediaCodec.INFO_OUTPUT_BUFFERS_CHANGED) {
            if (index >= 0) {
                val delayUs = audioClock?.delayForVideoUs(info.presentationTimeUs) ?: 0L
                if (delayUs > 0L) waitSync(delayUs)
                decoder.releaseOutputBuffer(index, !closed)
                if (!closed) rendered()
            }
            index = decoder.dequeueOutputBuffer(info, 0)
        }
    }

    private fun waitSync(delayUs: Long) {
        var remainingNs = delayUs * 1_000L
        syncLock.withLock {
            while (!closed && remainingNs > 0L) {
                try {
                    remainingNs = syncClosed.awaitNanos(remainingNs)
                } catch (_: InterruptedException) {
                    Thread.currentThread().interrupt()
                    return
                }
            }
        }
    }

    override fun close() {
        syncLock.withLock {
            closed = true
            syncClosed.signalAll()
        }
        val decoder = codec
        codec = null
        decoder?.release()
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
