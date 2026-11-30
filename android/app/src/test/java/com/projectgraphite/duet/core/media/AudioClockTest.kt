package com.projectgraphite.duet.core.media

import org.junit.Assert.assertEquals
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
}
