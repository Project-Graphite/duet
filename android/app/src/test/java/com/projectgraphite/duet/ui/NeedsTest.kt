package com.projectgraphite.duet.ui

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class NeedsTest {
    @Test
    fun aDismissedOrFirstRefusalCanBeAskedAgain() {
        assertFalse(deniedForGood(explainedBefore = false, explainsNow = false, answeredInMillis = 2_000))
        assertFalse(deniedForGood(explainedBefore = false, explainsNow = true, answeredInMillis = 2_000))
    }

    @Test
    fun aSecondRefusalNeedsSettings() {
        assertTrue(deniedForGood(explainedBefore = true, explainsNow = false, answeredInMillis = 2_000))
    }

    @Test
    fun anAnswerWithoutADialogNeedsSettings() {
        assertTrue(deniedForGood(explainedBefore = false, explainsNow = false, answeredInMillis = 100))
    }
}
