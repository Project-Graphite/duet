package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.media.VideoSize
import com.projectgraphite.duet.core.media.fitVideo
import org.junit.Assert.assertEquals
import org.junit.Test

class ScreenSizingTest {
    @Test
    fun aDisplayWithinMaxSizeKeepsItsSize() {
        assertEquals(VideoSize(1080, 2340), fitVideo(VideoSize(1080, 2340), 2400, 2))
    }

    @Test
    fun theLongestSideIsScaledToMaxSize() {
        assertEquals(VideoSize(886, 1920), fitVideo(VideoSize(1080, 2340), 1920, 2))
    }

    @Test
    fun landscapeScalesTheWidth() {
        assertEquals(VideoSize(1920, 886), fitVideo(VideoSize(2340, 1080), 1920, 2))
    }

    @Test
    fun sidesFollowTheEncoderAlignment() {
        assertEquals(VideoSize(880, 1920), fitVideo(VideoSize(1080, 2340), 1920, 16))
    }

    @Test
    fun oddSidesBecomeEven() {
        assertEquals(VideoSize(720, 1600), fitVideo(VideoSize(721, 1601), 1920, 1))
    }
}
