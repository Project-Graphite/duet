package com.projectgraphite.duet.feature.audio

import android.annotation.SuppressLint
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioPlaybackCaptureConfiguration
import android.media.AudioRecord
import android.media.projection.MediaProjection
import android.os.Build
import android.os.SystemClock
import androidx.annotation.RequiresApi
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.summary
import com.projectgraphite.duet.core.media.AacEncoder
import java.io.IOException

@RequiresApi(Build.VERSION_CODES.Q)
class AudioSession(private val stream: Stream, private val projection: MediaProjection, private val aac: Boolean) {
    private var record: AudioRecord? = null
    @Volatile private var running = true

    @SuppressLint("MissingPermission")
    fun run() {
        val capture = try {
            AudioRecord.Builder()
                .setAudioFormat(AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(SAMPLE_RATE).setChannelMask(AudioFormat.CHANNEL_IN_STEREO).build())
                .setBufferSizeInBytes(PACKET_BYTES * 8)
                .setAudioPlaybackCaptureConfig(
                    AudioPlaybackCaptureConfiguration.Builder(projection)
                        .addMatchingUsage(AudioAttributes.USAGE_MEDIA)
                        .addMatchingUsage(AudioAttributes.USAGE_GAME)
                        .addMatchingUsage(AudioAttributes.USAGE_UNKNOWN)
                        .build(),
                )
                .build()
        } catch (refused: UnsupportedOperationException) {
            return stream.reject("unavailable")
        }
        synchronized(this) { record = capture }
        val encoder = try {
            if (aac) AacEncoder(SAMPLE_RATE, CHANNELS, AAC_BITRATE) else null
        } catch (failed: RuntimeException) {
            synchronized(this) {
                record = null
                capture.release()
            }
            return stream.reject("unavailable")
        }
        try {
            if (!running) return
            stream.ready(AudioReady(if (encoder != null) "aac" else "pcm", SAMPLE_RATE, CHANNELS))
            try {
                capture.startRecording()
            } catch (stopped: IllegalStateException) {
                return stream.end("capture-lost", "audio capture could not start")
            }
            val start = SystemClock.elapsedRealtimeNanos() / 1000
            var frames = 0L
            var silentFrames = 0L
            while (running) {
                val packet = ByteArray(PACKET_BYTES)
                var filled = 0
                while (filled < PACKET_BYTES) {
                    val read = capture.read(packet, filled, PACKET_BYTES - filled)
                    if (read <= 0) {
                        if (running) stream.end("capture-lost", "audio capture stopped reading (code $read)")
                        return
                    }
                    filled += read
                }
                silentFrames = if (packet.all { it == 0.toByte() }) silentFrames + PACKET_BYTES / FRAME_BYTES else 0
                if (silentFrames >= SILENT_LIMIT_FRAMES) return stream.end("silent", "nothing played for 5 minutes")
                val pts = start + frames * 1_000_000 / SAMPLE_RATE
                if (encoder != null) encoder.encode(packet, pts, stream::packet) else stream.packet(0, pts, packet)
                frames += PACKET_BYTES / FRAME_BYTES
            }
        } catch (gone: IOException) {
            stream.close("write error ${gone.summary()}")
        } finally {
            encoder?.close()
            synchronized(this) {
                record = null
                capture.release()
            }
        }
    }

    @Synchronized
    fun close() {
        running = false
        record?.stop()
    }

    private companion object {
        const val SAMPLE_RATE = 48_000
        const val CHANNELS = 2
        const val FRAME_BYTES = 4
        const val PACKET_BYTES = SAMPLE_RATE / 100 * FRAME_BYTES
        const val AAC_BITRATE = 128_000
        const val SILENT_LIMIT_FRAMES = SAMPLE_RATE * 300L
    }
}
