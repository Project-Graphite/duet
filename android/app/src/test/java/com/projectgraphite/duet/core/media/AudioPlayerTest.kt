package com.projectgraphite.duet.core.media

import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.StreamPacket
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.IOException
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

class AudioPlayerTest {
    @Test
    fun pcmPathFeedsFakeSinkAndUpdatesAudioClock() {
        val nowNs = 1_000_000_000L
        val clock = AudioClock { nowNs }
        val sink = FakeAudioSink(bufferedFrames = 480)
        val player = AudioPlayer("pcm", clock = clock, sink = sink, nowNs = { nowNs })

        player.accept(StreamPacket(0, 100_000L, pcm(480, 1200)))
        player.accept(StreamPacket(0, 110_000L, pcm(480, 1200)))
        assertTrue(player.renderStep(1_000L))
        assertNull(clock.positionUs())

        player.accept(StreamPacket(0, 120_000L, pcm(480, 1200)))
        assertTrue(player.renderStep(1_010L))
        assertEquals(100_000L, clock.positionUs())
        assertEquals(2, sink.writes.size)
        assertEquals(1200.toShort(), sink.writes.last().last())

        assertThrows(IOException::class.java) {
            player.accept(StreamPacket(0, 130_000L, ByteArray(3)))
        }
        player.close()
        assertTrue(sink.closed)
        assertNull(clock.positionUs())
    }

    @Test
    fun aacPathWaitsForCodecConfigThenDecodesFramesIntoSink() {
        val nowNs = 2_000_000_000L
        val clock = AudioClock { nowNs }
        val sink = FakeAudioSink()
        val aac = FakeAacDecoder(pcm(1024, 900))
        val player = AudioPlayer("aac", away = true, clock = clock, sink = sink, aac = aac, nowNs = { nowNs })

        player.accept(StreamPacket(0, 0L, byteArrayOf(1, 2, 3)))
        assertEquals(0, aac.decodedCount)

        val config = byteArrayOf(0x11, 0x90.toByte())
        player.accept(StreamPacket(Stream.CODEC_CONFIG, 0L, config))
        assertArrayEquals(config, aac.configs.single())

        repeat(3) { index ->
            player.accept(StreamPacket(0, index * 21_333L, byteArrayOf(index.toByte())))
        }
        assertEquals(3, aac.decodedCount)
        assertTrue(player.renderStep(2_000L))
        assertNotNull(clock.positionUs())
        assertEquals(900.toShort(), sink.writes.single().last())

        player.close()
        assertTrue(aac.closed)
        assertTrue(sink.closed)
    }

    @Test
    fun audioFocusDucksPausesResumesAndNotifiesOnPermanentLoss() {
        val nowNs = 3_000_000_000L
        val clock = AudioClock { nowNs }
        val sink = FakeAudioSink(blockOnWrite = true)
        val focus = FakeAudioFocus(AudioFocusGrant.Granted)
        var stopped = 0
        val player = AudioPlayer("pcm", clock = clock, sink = sink, focus = focus, onStop = { stopped++ }, nowNs = { nowNs })

        player.start()
        assertTrue(sink.started)
        assertEquals(1.0f, sink.currentGain, 0f)

        focus.emit(AudioFocusChange.Duck)
        assertEquals(0.2f, sink.currentGain, 0f)

        focus.emit(AudioFocusChange.Gain)
        assertEquals(1.0f, sink.currentGain, 0f)

        focus.emit(AudioFocusChange.TransientLoss)
        assertEquals(0f, sink.currentGain, 0f)
        assertTrue(sink.paused)
        assertNull(clock.positionUs())

        focus.emit(AudioFocusChange.Gain)
        assertEquals(1.0f, sink.currentGain, 0f)

        focus.emit(AudioFocusChange.Loss)
        assertEquals(1, stopped)
        assertEquals(0f, sink.currentGain, 0f)

        player.close()
        player.close()
        assertEquals(1, focus.abandoned)
        assertTrue(sink.closed)
    }

    @Test
    fun startAfterCloseGivesAudioFocusBack() {
        val focus = FakeAudioFocus(AudioFocusGrant.Granted)
        val player = AudioPlayer(codec = "pcm", sink = FakeAudioSink(), focus = focus)
        player.close()
        assertEquals(1, focus.abandoned)
        player.start()
        assertEquals(2, focus.abandoned)
    }

    private fun pcm(frames: Int, sample: Short): ByteArray {
        val bytes = ByteArray(frames * AUDIO_FRAME_BYTES)
        val lo = (sample.toInt() and 0xff).toByte()
        val hi = ((sample.toInt() shr 8) and 0xff).toByte()
        for (frame in 0 until frames) {
            val base = frame * AUDIO_FRAME_BYTES
            bytes[base] = lo
            bytes[base + 1] = hi
            bytes[base + 2] = lo
            bytes[base + 3] = hi
        }
        return bytes
    }

    private class FakeAudioSink(
        override var bufferedFrames: Int = 0,
        private val blockOnWrite: Boolean = false,
    ) : AudioSink {
        private val lock = ReentrantLock()
        private val wakeup = lock.newCondition()
        val writes = mutableListOf<ShortArray>()
        @Volatile var currentGain = 1.0f
        @Volatile var started = false
        @Volatile var paused = false
        @Volatile var stopped = false
        @Volatile var closed = false

        override fun start() {
            lock.withLock {
                started = true
                paused = false
                wakeup.signalAll()
            }
        }

        override fun write(samples: ShortArray, offset: Int, count: Int): Int {
            if (blockOnWrite) {
                lock.withLock {
                    while (!stopped && !closed && !paused) {
                        try {
                            wakeup.await()
                        } catch (_: InterruptedException) {
                            Thread.currentThread().interrupt()
                            return -1
                        }
                    }
                    if (stopped || closed) return -1
                    return count
                }
            }
            if (stopped || closed) return -1
            writes += samples.copyOfRange(offset, offset + count)
            return count
        }

        override fun setGain(gain: Float) {
            currentGain = gain
        }

        override fun pause() {
            lock.withLock {
                paused = true
                wakeup.signalAll()
            }
        }

        override fun stop() {
            lock.withLock {
                stopped = true
                wakeup.signalAll()
            }
        }

        override fun close() {
            lock.withLock {
                closed = true
                wakeup.signalAll()
            }
        }
    }

    private class FakeAacDecoder(private val decodedPcm: ByteArray) : AacDecoder {
        val configs = mutableListOf<ByteArray>()
        var decodedCount = 0
        var closed = false

        override fun configure(config: ByteArray) {
            configs += config.copyOf()
        }

        override fun decode(payload: ByteArray, pts: Long, onPcm: (ByteArray, Int, Long) -> Unit) {
            decodedCount++
            onPcm(decodedPcm, decodedPcm.size, pts)
        }

        override fun close() {
            closed = true
        }
    }

    private class FakeAudioFocus(private val grant: AudioFocusGrant) : AudioFocus {
        private var listener: ((AudioFocusChange) -> Unit)? = null
        var abandoned = 0

        override fun request(listener: (AudioFocusChange) -> Unit): AudioFocusGrant {
            this.listener = listener
            return grant
        }

        override fun abandon() {
            abandoned++
        }

        fun emit(change: AudioFocusChange) {
            listener?.invoke(change)
        }
    }
}
