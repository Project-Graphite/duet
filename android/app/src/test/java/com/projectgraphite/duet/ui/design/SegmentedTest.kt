package com.projectgraphite.duet.ui.design

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SegmentedTest {
    @Test
    fun shortChoicesThatFitBecomeSegments() {
        assertTrue(segmented(listOf(60, 90), 600, 6, 16))
        assertTrue(segmented(listOf(100, 100, 100, 100), 4 * 132 + 3 * 6, 6, 16))
    }

    @Test
    fun tooManyTooFewOrTooWideChoicesUseASheet() {
        assertFalse(segmented(listOf(40, 40, 40, 40, 40), 2_000, 6, 16))
        assertFalse(segmented(listOf(40), 2_000, 6, 16))
        assertFalse(segmented(listOf(100, 100, 101, 100), 4 * 132 + 3 * 6, 6, 16))
    }
}
