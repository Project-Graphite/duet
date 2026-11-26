package com.projectgraphite.duet.feature.camera

import com.projectgraphite.duet.core.media.VideoSize
import kotlinx.serialization.SerializationException
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test

class CameraNegotiationTest {
    @Test
    fun requestsOutOfRangeAreMalformed() {
        assertEquals(30, CameraRequest(Facing.Back, 1280, 720, 30, 4_000_000).fps)
        listOf(
            { CameraRequest(Facing.Back, 0, 720, 30, 4_000_000) },
            { CameraRequest(Facing.Back, 1280, 720, 1000, 4_000_000) },
            { CameraRequest(Facing.Back, 1280, 720, 30, 0) },
        ).forEach { assertThrows(SerializationException::class.java) { it() } }
    }

    @Test
    fun exactSizeWins() {
        assertEquals(VideoSize(1280, 720), nearestSize(VideoSize(1280, 720), SIZES))
    }

    @Test
    fun sameAspectBeatsCloserArea() {
        assertEquals(VideoSize(1920, 1080), nearestSize(VideoSize(1600, 900), listOf(VideoSize(1440, 1080), VideoSize(1920, 1080), VideoSize(640, 360))))
    }

    @Test
    fun nearestAreaWithinTheAspect() {
        assertEquals(VideoSize(1280, 720), nearestSize(VideoSize(1366, 768), SIZES))
    }

    @Test
    fun otherAspectWhenNoneMatches() {
        assertEquals(VideoSize(1280, 960), nearestSize(VideoSize(1280, 720), listOf(VideoSize(640, 480), VideoSize(1280, 960), VideoSize(2560, 1920))))
    }

    @Test
    fun fixedRangeAtTheRequestedRateWins() {
        assertEquals(30..30, nearestFpsRange(30, listOf(15..30, 30..30, 7..30, 60..60)))
    }

    @Test
    fun nearestUpperRateWhenTheRequestIsUnavailable() {
        assertEquals(24..24, nearestFpsRange(25, listOf(15..15, 24..24, 30..30, 60..60)))
        assertEquals(60..60, nearestFpsRange(90, listOf(15..30, 30..30, 60..60)))
    }

    private companion object {
        val SIZES = listOf(VideoSize(1920, 1080), VideoSize(1280, 720), VideoSize(640, 480), VideoSize(320, 240))
    }
}
