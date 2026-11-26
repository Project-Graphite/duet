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
import java.io.IOException

@RequiresApi(Build.VERSION_CODES.Q)
class AudioSession(private val stream: Stream, private val projection: MediaProjection) {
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
        try {
            if (!running) return
            stream.ready(AudioReady("pcm", SAMPLE_RATE, CHANNELS))
            try {
                capture.startRecording()
            } catch (stopped: IllegalStateException) {
                return stream.end("capture-lost", "audio capture could not start")
            }
            val start = SystemClock.elapsedRealtimeNanos() / 1000
            var frames = 0L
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
                stream.packet(0, start + frames * 1_000_000 / SAMPLE_RATE, packet)
                frames += PACKET_BYTES / FRAME_BYTES
            }
        } catch (gone: IOException) {
            stream.close("write error ${gone.summary()}")
        } finally {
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
    }
}
