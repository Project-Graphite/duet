package com.projectgraphite.duet.core.media

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class AudioJitterBufferTest {
    private val chunkFrames = 480

    @Test
    fun holdsRefillUntilTargetIsReachedForWifiAndAway() {
        val wifi = AudioJitterBuffer(AudioJitterBuffer.WIFI_TARGET_MS)
        val out = ShortArray(chunkFrames * AUDIO_CHANNELS)
        wifi.push(pcm(960, 1000), ptsUs = 100_000L, nowMs = 0L)
        val silent = wifi.pull(out, chunkFrames, nowMs = 10L)
        assertTrue(wifi.refilling)
        assertTrue(silent.silent)
        assertNull(silent.endPtsUs)
        assertEquals(960, wifi.bufferedFrames)
        assertTrue(out.all { it == 0.toShort() })

        wifi.push(pcm(480, 1000), ptsUs = 120_000L, nowMs = 20L)
        val playing = wifi.pull(out, chunkFrames, nowMs = 20L)
        assertFalse(wifi.refilling)
        assertFalse(playing.silent)
        assertEquals(960, wifi.bufferedFrames)
        assertEquals(110_000L, playing.endPtsUs)
        assertEquals(4.toShort(), out[0])
        assertEquals(1000.toShort(), out[239 * 2])
        assertEquals(1000.toShort(), out[479 * 2])

        val away = AudioJitterBuffer(AudioJitterBuffer.AWAY_TARGET_MS)
        away.push(pcm(2400, 1000), ptsUs = 0L, nowMs = 0L)
        assertTrue(away.pull(out, chunkFrames, nowMs = 10L).silent)
        assertTrue(away.refilling)
        away.push(pcm(480, 1000), ptsUs = 50_000L, nowMs = 20L)
        assertFalse(away.pull(out, chunkFrames, nowMs = 20L).silent)
        assertFalse(away.refilling)
    }

    @Test
    fun underrunStepsTargetUpToMaxWithoutDoubleCountingDuringRefill() {
        val buffer = AudioJitterBuffer(AudioJitterBuffer.WIFI_TARGET_MS)
        val out = ShortArray(chunkFrames * AUDIO_CHANNELS)
        buffer.push(pcm(1440, 500), ptsUs = 0L, nowMs = 0L)
        repeat(3) { buffer.pull(out, chunkFrames, nowMs = it * 10L) }
        assertEquals(0, buffer.bufferedFrames)
        assertFalse(buffer.refilling)

        val underrun = buffer.pull(out, chunkFrames, nowMs = 30L)
        assertTrue(underrun.silent)
        assertTrue(buffer.refilling)
        assertEquals(1, buffer.underruns)
        assertEquals(40, buffer.targetMs)

        buffer.pull(out, chunkFrames, nowMs = 40L)
        assertEquals(1, buffer.underruns)
        assertEquals(40, buffer.targetMs)

        var now = 50L
        repeat(10) {
            val frames = buffer.targetMs * 48
            buffer.push(pcm(frames, 500), ptsUs = now * 1_000L, nowMs = now)
            repeat(frames / chunkFrames + 1) {
                buffer.pull(out, chunkFrames, nowMs = now)
                now += 10L
            }
        }
        assertEquals(AudioJitterBuffer.MAX_TARGET_MS, buffer.targetMs)
    }

    @Test
    fun cleanPlayDecaysTargetByFiveMillisecondsEveryFiveSeconds() {
        val buffer = AudioJitterBuffer(AudioJitterBuffer.WIFI_TARGET_MS)
        val out = ShortArray(chunkFrames * AUDIO_CHANNELS)
        var now = 1_000L
        repeat(2) {
            val frames = buffer.targetMs * 48
            buffer.push(pcm(frames, 500), ptsUs = now * 1_000L, nowMs = now)
            repeat(frames / chunkFrames + 1) {
                buffer.pull(out, chunkFrames, nowMs = now)
                now += 10L
            }
        }
        assertEquals(50, buffer.targetMs)
        val changedAt = now - 10L
        buffer.push(pcm(50 * 48, 500), ptsUs = now * 1_000L, nowMs = now)
        buffer.pull(out, chunkFrames, nowMs = now)
        assertFalse(buffer.refilling)

        buffer.push(pcm(chunkFrames, 500), ptsUs = (changedAt + 4_999L) * 1_000L, nowMs = changedAt + 4_999L)
        buffer.pull(out, chunkFrames, nowMs = changedAt + 4_999L)
        assertEquals(50, buffer.targetMs)

        val expected = listOf(45, 40, 35, 30, 30)
        var tick = changedAt + 5_000L
        for (target in expected) {
            buffer.push(pcm(chunkFrames, 500), ptsUs = tick * 1_000L, nowMs = tick)
            buffer.pull(out, chunkFrames, nowMs = tick)
            assertEquals(target, buffer.targetMs)
            tick += 5_000L
        }
    }

    @Test
    fun overflowRampsGainDownDropsOldestFramesAndRampsBackUp() {
        val buffer = AudioJitterBuffer(AudioJitterBuffer.WIFI_TARGET_MS)
        val out = ShortArray(chunkFrames * AUDIO_CHANNELS)
        buffer.push(pcm(1440, 1000), ptsUs = 0L, nowMs = 0L)
        buffer.pull(out, chunkFrames, nowMs = 10L)
        assertEquals(960, buffer.bufferedFrames)

        buffer.push(pcm(4320, 1000), ptsUs = 30_000L, nowMs = 20L)
        assertEquals(5280, buffer.bufferedFrames)

        val result = buffer.pull(out, chunkFrames, nowMs = 20L, outputQueuedFrames = 0)
        assertFalse(result.silent)
        assertEquals(3600L, buffer.droppedFrames)
        assertEquals(1200, buffer.bufferedFrames)
        assertEquals(95_000L, result.endPtsUs)
        assertEquals(995.toShort(), out[0])
        assertEquals(0.toShort(), out[239 * 2])
        assertEquals(1000.toShort(), out[479 * 2])
        for (frame in 1..239) {
            assertTrue(out[frame * 2] <= out[(frame - 1) * 2])
        }
        for (frame in 240..479) {
            assertTrue(out[frame * 2] >= out[(frame - 1) * 2])
        }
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
}
