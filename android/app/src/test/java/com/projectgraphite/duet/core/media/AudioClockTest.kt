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
}
