package com.projectgraphite.duet.core.media

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AvcLimitsTest {
    @Test
    fun findsDecoderAlignedDimensionsWithinTheStreamCaps() {
        val limits = avcLimits(1920, 464, 1280, 30) { width, height, fps ->
            fps.takeIf { width % 16 == 0 && height % 16 == 0 }
        }
        assertEquals(AvcLimits(1265, 30), limits)
    }

    @Test
    fun preservesPortraitOrientation() {
        assertEquals(AvcLimits(1920, 60), avcLimits(1080, 1920, 2560, 120) { width, height, _ ->
            60.takeIf { width == 1080 && height == 1920 }
        })
    }

    @Test
    fun rejectsADisplayWhenEverySizeIsUnsupported() {
        assertNull(avcLimits(1920, 464, 1280, 30) { _, _, _ -> null })
    }
}
