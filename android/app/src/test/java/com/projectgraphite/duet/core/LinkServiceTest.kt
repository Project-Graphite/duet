package com.projectgraphite.duet.core

import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Test

class LinkServiceTest {
    private fun stops(vararg needs: Pair<Boolean, Long>) = runBlocking {
        var stops = 0
        flow {
            needs.forEach { (needed, millis) ->
                emit(needed)
                delay(millis)
            }
        }.whenUnneededFor(200) { stops++ }
        stops
    }

    @Test
    fun theLinkStopsOnceNothingHasNeededItForAWhile() {
        assertEquals(1, stops(true to 0, false to 600))
    }

    @Test
    fun aGapBetweenThePickerAndTheTransferKeepsTheLink() {
        assertEquals(0, stops(true to 0, false to 20, true to 400))
    }

    @Test
    fun theWaitStartsAgainAfterEachUse() {
        assertEquals(1, stops(false to 20, true to 20, false to 600))
    }
}
