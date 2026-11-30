package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenRetryTest {
    @Test
    fun retriesEveryTwoSecondsAndDoesNotAttemptAtTheDeadline() {
        var now = 10_000L
        val retry = PcScreenRetry { now }
        for (attempt in 1..14) {
            assertEquals(2_000L, retry.remaining())
            now += retry.remaining()
            assertEquals(10_000L + attempt * 2_000L, now)
            assertFalse(retry.expired())
            retry.attempted()
        }
        assertEquals(2_000L, retry.remaining())
        now += retry.remaining()
        assertTrue(retry.expired())
        assertEquals(0L, retry.remaining())
    }

    @Test
    fun anAttemptStillOpeningIsLeftAloneAndOnlyAnIdleTickStartsOne() {
        var now = 0L
        val retry = PcScreenRetry { now }
        now = 2_000L
        assertTrue(retry.attemptDue(inFlight = false))
        retry.attempted()
        for (tick in 1..10) {
            now += 2_000L
            assertFalse(retry.attemptDue(inFlight = true))
        }
        assertTrue(retry.attemptDue(inFlight = false))
        now = 30_000L
        assertFalse(retry.attemptDue(inFlight = false))
    }

    @Test
    fun aLateAttemptCannotExtendTheDeadline() {
        var now = 0L
        val retry = PcScreenRetry { now }
        now = 29_500L
        assertEquals(0L, retry.remaining())
        retry.attempted()
        assertEquals(500L, retry.remaining())
        now = 30_000L
        assertTrue(retry.expired())
    }
}
