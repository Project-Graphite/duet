package com.projectgraphite.duet.core.media

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import com.projectgraphite.duet.core.link.Stream
import java.io.Closeable
import java.io.IOException

internal class AacEncoder(sampleRate: Int, channels: Int, bitrate: Int) : Closeable {
    private val codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC)
    private val info = MediaCodec.BufferInfo()

    init {
        val format = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, sampleRate, channels).apply {
            setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
            setInteger(MediaFormat.KEY_BIT_RATE, bitrate)
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 16_384)
        }
        try {
            codec.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            codec.start()
        } catch (failed: RuntimeException) {
            codec.release()
            throw failed
        }
    }

    fun encode(pcm: ByteArray, pts: Long, onPacket: (flags: Int, pts: Long, payload: ByteArray) -> Unit) = try {
        feed(pcm, pts, onPacket)
    } catch (failed: IllegalStateException) {
        throw IOException("AAC encoder failed: ${failed.message}", failed)
    }

    private fun feed(pcm: ByteArray, pts: Long, onPacket: (flags: Int, pts: Long, payload: ByteArray) -> Unit) {
        val index = codec.dequeueInputBuffer(INPUT_TIMEOUT_US)
        if (index < 0) throw IOException("AAC encoder took no input for ${INPUT_TIMEOUT_US / 1000} ms")
        val input = checkNotNull(codec.getInputBuffer(index))
        input.clear()
        input.put(pcm)
        codec.queueInputBuffer(index, 0, pcm.size, pts, 0)
        var output = codec.dequeueOutputBuffer(info, 0L)
        while (output != MediaCodec.INFO_TRY_AGAIN_LATER) {
            if (output >= 0) {
                if (info.size > 0) {
                    val payload = ByteArray(info.size)
                    checkNotNull(codec.getOutputBuffer(output)).apply {
                        position(info.offset)
                        limit(info.offset + info.size)
                    }.get(payload)
                    onPacket(if (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0) Stream.CODEC_CONFIG else 0, info.presentationTimeUs, payload)
                }
                codec.releaseOutputBuffer(output, false)
            }
            output = codec.dequeueOutputBuffer(info, 0L)
        }
    }

    override fun close() = codec.release()

    private companion object {
        const val INPUT_TIMEOUT_US = 2_000_000L
    }
}
