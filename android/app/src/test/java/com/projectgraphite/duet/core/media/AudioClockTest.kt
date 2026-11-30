package com.projectgraphite.duet.core.media

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Test

class AudioClockTest {
    @Test
    fun computesPlaybackPositionFromWrittenEndMinusBufferedFramesAndElapsedTime() {
        var nowNs = 1_000_000_000L
        val clock = AudioClock { nowNs }
        assertNull(clock.positionUs())

        clock.update(writtenEndPtsUs = 500_000L, bufferedFrames = 960, sampleRate = AUDIO_SAMPLE_RATE)
        assertEquals(480_000L, clock.positionUs())

        nowNs += 15_000_000L
        assertEquals(495_000L, clock.positionUs())

        nowNs += 600_000_000L
        assertNull(clock.positionUs())

        clock.update(writtenEndPtsUs = 600_000L, bufferedFrames = 0, sampleRate = AUDIO_SAMPLE_RATE)
        assertEquals(600_000L, clock.positionUs())
        clock.reset()
        assertNull(clock.positionUs())
    }

    @Test
    fun videoSyncDecisionRespectsToleranceBehindThresholdAndOneHundredMillisecondCap() {
        assertEquals(0L, videoSyncDelayUs(videoPtsUs = 1_000_000L, audioPtsUs = null))
        assertEquals(0L, videoSyncDelayUs(videoPtsUs = 900_000L, audioPtsUs = 1_000_000L))
        assertEquals(0L, videoSyncDelayUs(videoPtsUs = 960_000L, audioPtsUs = 1_000_000L))
        assertEquals(0L, videoSyncDelayUs(videoPtsUs = 1_000_000L, audioPtsUs = 1_000_000L))
        assertEquals(0L, videoSyncDelayUs(videoPtsUs = 1_040_000L, audioPtsUs = 1_000_000L))
        assertEquals(30_000L, videoSyncDelayUs(videoPtsUs = 1_070_000L, audioPtsUs = 1_000_000L))
        assertEquals(100_000L, videoSyncDelayUs(videoPtsUs = 1_140_000L, audioPtsUs = 1_000_000L))
        assertEquals(100_000L, videoSyncDelayUs(videoPtsUs = 1_300_000L, audioPtsUs = 1_000_000L))
        assertEquals(0L, videoSyncDelayUs(videoPtsUs = 4_000_000L, audioPtsUs = 1_000_000L))
    }

    @Test
    fun clockDelayUsesLivePlaybackPosition() {
        var nowNs = 10_000_000_000L
        val clock = AudioClock { nowNs }
        clock.update(writtenEndPtsUs = 1_020_000L, bufferedFrames = 960, sampleRate = AUDIO_SAMPLE_RATE)
        assertEquals(0L, clock.delayForVideoUs(1_030_000L))
        assertEquals(40_000L, clock.delayForVideoUs(1_080_000L))
        assertEquals(100_000L, clock.delayForVideoUs(1_250_000L))
        nowNs += 50_000_000L
        assertEquals(0L, clock.delayForVideoUs(1_080_000L))
    }

    @Test
    fun steadyAudioLagNeverSchedulesAnyFrameBeyondOneHundredMilliseconds() {
        var nowNs = 10_000_000_000L
        val clock = AudioClock { nowNs }
        val pacer = VideoSyncPacer(clock) { nowNs }
        var worstDelayNs = 0L
        for (frame in 0 until 600) {
            val videoPtsUs = 5_000_000L + frame * 16_667L
            clock.update(writtenEndPtsUs = videoPtsUs - 250_000L, bufferedFrames = 0, sampleRate = AUDIO_SAMPLE_RATE)
            val renderNs = pacer.renderTimeNs(videoPtsUs)
            if (renderNs != null) worstDelayNs = maxOf(worstDelayNs, renderNs - nowNs)
            nowNs += 16_667_000L
        }
        assertEquals(AV_SYNC_MAX_DELAY_US * 1_000L, worstDelayNs)
    }

    @Test
    fun noHoldWhenAudioIsAbsentOrStaleOrInStep() {
        var nowNs = 10_000_000_000L
        val clock = AudioClock { nowNs }
        val pacer = VideoSyncPacer(clock) { nowNs }
        assertNull(pacer.renderTimeNs(5_000_000L))
        clock.update(writtenEndPtsUs = 5_000_000L, bufferedFrames = 0, sampleRate = AUDIO_SAMPLE_RATE)
        assertNull(pacer.renderTimeNs(5_020_000L))
        clock.update(writtenEndPtsUs = 4_800_000L, bufferedFrames = 0, sampleRate = AUDIO_SAMPLE_RATE)
        nowNs += AUDIO_CLOCK_STALE_US * 1_000L + 1_000_000L
        assertNull(pacer.renderTimeNs(5_000_000L))
    }

    @Test
    fun limitsHeldFramesSoTheDecoderNeverRunsOutOfOutputBuffers() {
        var nowNs = 10_000_000_000L
        val clock = AudioClock { nowNs }
        val pacer = VideoSyncPacer(clock) { nowNs }
        clock.update(writtenEndPtsUs = 4_800_000L, bufferedFrames = 0, sampleRate = AUDIO_SAMPLE_RATE)
        val held = (0 until 10).count { pacer.renderTimeNs(5_000_000L + it * 1_000L) != null }
        assertEquals(AV_SYNC_MAX_PENDING_FRAMES, held)
        nowNs += 100_000_000L
        assertNotNull(pacer.renderTimeNs(5_000_000L))
    }
}