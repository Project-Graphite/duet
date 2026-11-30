package com.projectgraphite.duet.core.media

import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTimestamp
import android.media.AudioTrack
import android.media.MediaCodec
import android.media.MediaFormat
import android.os.Process
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.StreamPacket
import java.io.Closeable
import java.io.IOException
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicLong
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

internal enum class AudioFocusGrant { Granted, Delayed, Failed }

internal enum class AudioFocusChange { Gain, Duck, TransientLoss, Loss }

internal interface AudioFocus {
    fun request(listener: (AudioFocusChange) -> Unit): AudioFocusGrant
    fun abandon()
}

internal interface AudioSink : Closeable {
    val bufferedFrames: Int
    fun start()
    fun write(samples: ShortArray, offset: Int, count: Int): Int
    fun setGain(gain: Float)
    fun pause()
    fun stop()
}

internal interface AacDecoder : Closeable {
    fun configure(config: ByteArray)
    fun decode(payload: ByteArray, pts: Long, onPcm: (ByteArray, Int, Long) -> Unit)
}

internal class AudioTrackSink(
    private val sampleRate: Int = AUDIO_SAMPLE_RATE,
    private val channels: Int = AUDIO_CHANNELS,
) : AudioSink {
    private val track: AudioTrack
    private val timestamp = AudioTimestamp()
    private val writtenFrames = AtomicLong(0L)
    private var released = false
    private var lastHead = 0L
    private var headWraps = 0L
    private var prioritySet = false

    init {
        val minBytes = AudioTrack.getMinBufferSize(sampleRate, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT).coerceAtLeast(0)
        val created = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MOVIE)
                    .build(),
            )
            .setAudioFormat(
                AudioFormat.Builder()
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(sampleRate)
                    .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
                    .build(),
            )
            .setBufferSizeInBytes(maxOf(minBytes, sampleRate / 1_000 * AUDIO_FRAME_BYTES * 40))
            .setTransferMode(AudioTrack.MODE_STREAM)
            .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
            .build()
        if (created.state != AudioTrack.STATE_INITIALIZED) {
            created.release()
            throw IOException("AudioTrack failed to initialize")
        }
        track = created
    }

    override val bufferedFrames: Int
        @Synchronized get() {
            if (released) return 0
            val played = if (track.getTimestamp(timestamp) && timestamp.framePosition >= 0L) {
                val elapsedNs = (System.nanoTime() - timestamp.nanoTime).coerceIn(0L, 500_000_000L)
                timestamp.framePosition + elapsedNs * sampleRate / 1_000_000_000L
            } else {
                val head = track.playbackHeadPosition.toLong() and 0xffffffffL
                if (head < lastHead) headWraps++
                lastHead = head
                (headWraps shl 32) or head
            }
            return (writtenFrames.get() - played).coerceIn(0L, track.bufferSizeInFrames.toLong()).toInt()
        }

    @Synchronized
    override fun start() {
        if (!released && track.playState != AudioTrack.PLAYSTATE_PLAYING) track.play()
    }

    override fun write(samples: ShortArray, offset: Int, count: Int): Int {
        if (!prioritySet) {
            prioritySet = true
            Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO)
        }
        val written = track.write(samples, offset, count, AudioTrack.WRITE_BLOCKING)
        if (written > 0) writtenFrames.addAndGet((written / channels).toLong())
        return written
    }

    @Synchronized
    override fun setGain(gain: Float) {
        if (!released) track.setVolume(gain.coerceIn(0f, 1f))
    }

    @Synchronized
    override fun pause() {
        if (!released && track.playState == AudioTrack.PLAYSTATE_PLAYING) {
            track.pause()
            track.flush()
            writtenFrames.set(0L)
            lastHead = 0L
            headWraps = 0L
        }
    }

    @Synchronized
    override fun stop() {
        if (!released && track.playState != AudioTrack.PLAYSTATE_STOPPED) {
            track.pause()
            track.flush()
            track.stop()
        }
        writtenFrames.set(0L)
        lastHead = 0L
        headWraps = 0L
    }

    @Synchronized
    override fun close() {
        if (released) return
        stop()
        released = true
        track.release()
    }
}

internal class MediaCodecAacDecoder(
    private val sampleRate: Int = AUDIO_SAMPLE_RATE,
    private val channels: Int = AUDIO_CHANNELS,
    private val bitrate: Int? = null,
) : AacDecoder {
    private var codec: MediaCodec? = null
    private var lastConfig: ByteArray? = null
    private val info = MediaCodec.BufferInfo()
    private var scratch = ByteArray(8192)
    private var closed = false

    @Synchronized
    override fun configure(config: ByteArray) {
        if (config.size !in 2..64) throw IOException("AAC codec config out of range")
        if (closed || (codec != null && lastConfig?.contentEquals(config) == true)) return
        release()
        val format = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, sampleRate, channels).apply {
            setByteBuffer("csd-0", ByteBuffer.wrap(config))
            setInteger(MediaFormat.KEY_IS_ADTS, 0)
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 16_384)
            bitrate?.let { setInteger(MediaFormat.KEY_BIT_RATE, it) }
        }
        val decoder = MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_AUDIO_AAC)
        try {
            decoder.configure(format, null, null, 0)
            decoder.start()
            codec = decoder
            lastConfig = config.copyOf()
        } catch (failed: RuntimeException) {
            decoder.release()
            throw failed
        }
    }

    @Synchronized
    override fun decode(payload: ByteArray, pts: Long, onPcm: (ByteArray, Int, Long) -> Unit) {
        val decoder = codec ?: return
        drain(decoder, 0L, onPcm)
        val index = decoder.dequeueInputBuffer(10_000L)
        if (index >= 0) {
            val input = checkNotNull(decoder.getInputBuffer(index))
            input.clear()
            if (payload.size > input.remaining()) throw IOException("AAC packet will not fit into the decoder")
            input.put(payload)
            decoder.queueInputBuffer(index, 0, payload.size, pts, 0)
        }
        drain(decoder, 5_000L, onPcm)
    }

    private fun drain(decoder: MediaCodec, timeoutUs: Long, onPcm: (ByteArray, Int, Long) -> Unit) {
        var index = decoder.dequeueOutputBuffer(info, timeoutUs)
        while (index >= 0 || index == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED || index == MediaCodec.INFO_OUTPUT_BUFFERS_CHANGED) {
            if (index >= 0) {
                if (info.size > 0) {
                    val output = decoder.getOutputBuffer(index)
                    if (output != null) {
                        if (info.size > scratch.size) scratch = ByteArray(info.size)
                        output.position(info.offset)
                        output.limit(info.offset + info.size)
                        output.get(scratch, 0, info.size)
                        onPcm(scratch, info.size, info.presentationTimeUs)
                    }
                }
                decoder.releaseOutputBuffer(index, false)
            }
            index = decoder.dequeueOutputBuffer(info, 0L)
        }
    }

    @Synchronized
    override fun close() {
        closed = true
        release()
    }

    private fun release() {
        val decoder = codec
        codec = null
        lastConfig = null
        decoder?.release()
    }
}

internal class AndroidAudioFocus(private val manager: AudioManager) : AudioFocus {
    private var active: AudioFocusRequest? = null

    @Synchronized
    override fun request(listener: (AudioFocusChange) -> Unit): AudioFocusGrant {
        abandon()
        val request = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN)
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MOVIE)
                    .build(),
            )
            .setAcceptsDelayedFocusGain(true)
            .setWillPauseWhenDucked(false)
            .setOnAudioFocusChangeListener { change ->
                when (change) {
                    AudioManager.AUDIOFOCUS_GAIN -> listener(AudioFocusChange.Gain)
                    AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK -> listener(AudioFocusChange.Duck)
                    AudioManager.AUDIOFOCUS_LOSS_TRANSIENT -> listener(AudioFocusChange.TransientLoss)
                    AudioManager.AUDIOFOCUS_LOSS -> listener(AudioFocusChange.Loss)
                }
            }
            .build()
        val result = manager.requestAudioFocus(request)
        if (result == AudioManager.AUDIOFOCUS_REQUEST_GRANTED || result == AudioManager.AUDIOFOCUS_REQUEST_DELAYED) {
            active = request
        }
        return when (result) {
            AudioManager.AUDIOFOCUS_REQUEST_GRANTED -> AudioFocusGrant.Granted
            AudioManager.AUDIOFOCUS_REQUEST_DELAYED -> AudioFocusGrant.Delayed
            else -> AudioFocusGrant.Failed
        }
    }

    @Synchronized
    override fun abandon() {
        val current = active ?: return
        active = null
        manager.abandonAudioFocusRequest(current)
    }
}

internal class AudioPlayer(
    private val codec: String,
    private val sampleRate: Int = AUDIO_SAMPLE_RATE,
    private val channels: Int = AUDIO_CHANNELS,
    away: Boolean = false,
    private val clock: AudioClock = AudioClock(),
    private val sink: AudioSink,
    private val aac: AacDecoder? = null,
    private val focus: AudioFocus? = null,
    private val onStop: () -> Unit = {},
    private val nowNs: () -> Long = System::nanoTime,
) : Closeable {
    private enum class PlayState { Playing, Paused, Lost }

    private val lock = ReentrantLock()
    private val stateChanged = lock.newCondition()
    private val closed = AtomicBoolean(false)
    private val jitter = AudioJitterBuffer(
        if (away) AudioJitterBuffer.AWAY_TARGET_MS else AudioJitterBuffer.WIFI_TARGET_MS,
        sampleRate,
    )
    private val renderFrames = sampleRate / 100
    private val renderBuffer = ShortArray(renderFrames * channels)
    private var playState = PlayState.Playing
    private var aacConfigured = false
    private var renderThread: Thread? = null

    fun start() {
        val grant = focus?.request(::onFocusChange) ?: AudioFocusGrant.Granted
        var lost = false
        lock.withLock {
            if (closed.get()) {
                focus?.abandon()
                return
            }
            when (grant) {
                AudioFocusGrant.Granted -> {
                    playState = PlayState.Playing
                    sink.setGain(1.0f)
                    sink.start()
                }
                AudioFocusGrant.Delayed -> {
                    playState = PlayState.Paused
                    sink.setGain(0f)
                }
                AudioFocusGrant.Failed -> {
                    playState = PlayState.Lost
                    sink.setGain(0f)
                    lost = true
                }
            }
            if (!lost) {
                renderThread = Thread(::renderLoop, "PC audio player").apply {
                    isDaemon = true
                    start()
                }
            }
        }
        if (lost) onStop()
    }

    fun accept(packet: StreamPacket) {
        if (closed.get()) return
        if (packet.flags and Stream.CODEC_CONFIG != 0) {
            if (codec == "aac") {
                val decoder = aac ?: throw IOException("AAC decoder missing")
                decoder.configure(packet.payload)
                aacConfigured = true
            }
            return
        }
        if (codec == "pcm") {
            if (packet.payload.size % AUDIO_FRAME_BYTES != 0) throw IOException("PCM audio packet has an invalid length")
            lock.withLock {
                if (playState == PlayState.Playing && !closed.get()) {
                    jitter.push(packet.payload, packet.payload.size, packet.pts, nowNs() / 1_000_000L)
                }
            }
            return
        }
        if (codec == "aac") {
            if (!aacConfigured) return
            val active = lock.withLock { playState == PlayState.Playing && !closed.get() }
            if (!active) return
            val decoder = aac ?: throw IOException("AAC decoder missing")
            decoder.decode(packet.payload, packet.pts) { pcm, length, pts ->
                lock.withLock {
                    if (playState == PlayState.Playing && !closed.get()) {
                        jitter.push(pcm, length, pts, nowNs() / 1_000_000L)
                    }
                }
            }
        }
    }

    fun renderStep(nowMs: Long = nowNs() / 1_000_000L): Boolean {
        val active = lock.withLock { playState == PlayState.Playing && !closed.get() }
        if (!active) {
            clock.reset()
            return true
        }
        val pull = lock.withLock { jitter.pull(renderBuffer, renderFrames, nowMs) }
        val written = sink.write(renderBuffer, 0, pull.frames * channels)
        if (written < 0) return false
        if (pull.silent || pull.endPtsUs == null) clock.reset()
        else clock.update(pull.endPtsUs, sink.bufferedFrames, sampleRate)
        return true
    }

    private fun renderLoop() {
        var failed = false
        while (!closed.get()) {
            val active = lock.withLock {
                while (!closed.get() && playState == PlayState.Paused) {
                    try {
                        stateChanged.await()
                    } catch (_: InterruptedException) {
                        Thread.currentThread().interrupt()
                        return
                    }
                }
                !closed.get() && playState == PlayState.Playing
            }
            if (!active) break
            try {
                if (!renderStep()) {
                    failed = !closed.get()
                    break
                }
            } catch (_: IOException) {
                failed = !closed.get()
                break
            } catch (_: IllegalStateException) {
                failed = !closed.get()
                break
            }
        }
        if (failed) onStop()
    }

    private fun onFocusChange(change: AudioFocusChange) {
        var lost = false
        lock.withLock {
            if (closed.get()) return
            when (change) {
                AudioFocusChange.Gain -> {
                    val wasPaused = playState != PlayState.Playing
                    playState = PlayState.Playing
                    if (wasPaused) jitter.clear()
                    sink.setGain(1.0f)
                    if (wasPaused) sink.start()
                    stateChanged.signalAll()
                }
                AudioFocusChange.Duck -> {
                    if (playState == PlayState.Playing) sink.setGain(DUCK_GAIN)
                }
                AudioFocusChange.TransientLoss -> {
                    playState = PlayState.Paused
                    jitter.clear()
                    clock.reset()
                    sink.setGain(0f)
                    sink.pause()
                    stateChanged.signalAll()
                }
                AudioFocusChange.Loss -> {
                    playState = PlayState.Lost
                    jitter.clear()
                    clock.reset()
                    sink.setGain(0f)
                    sink.pause()
                    stateChanged.signalAll()
                    lost = true
                }
            }
        }
        if (lost) onStop()
    }

    override fun close() {
        if (!closed.compareAndSet(false, true)) return
        val thread: Thread?
        lock.withLock {
            playState = PlayState.Lost
            thread = renderThread
            renderThread = null
            stateChanged.signalAll()
        }
        sink.stop()
        if (thread != null && thread !== Thread.currentThread()) {
            try {
                thread.join(1_000L)
            } catch (_: InterruptedException) {
                Thread.currentThread().interrupt()
            }
        }
        focus?.abandon()
        sink.close()
        aac?.close()
        clock.reset()
    }

    private companion object {
        const val DUCK_GAIN = 0.2f
    }
}
