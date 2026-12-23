package com.projectgraphite.duet.feature.clipboard

import org.junit.Assert.assertEquals
import org.junit.Test

class ClipboardImageTest {
    @Test
    fun screenshotsDecodeAtFullSize() {
        assertEquals(1, sampleSize(1440, 3120))
        assertEquals(1, sampleSize(1, 1))
    }

    @Test
    fun cameraPhotosDecodeSmaller() {
        assertEquals(2, sampleSize(4000, 3000))
        assertEquals(4, sampleSize(8160, 6120))
        assertEquals(8, sampleSize(16320, 12240))
    }

    @Test
    fun unreadableBoundsStillEnd() {
        assertEquals(1, sampleSize(-1, -1))
    }
}
