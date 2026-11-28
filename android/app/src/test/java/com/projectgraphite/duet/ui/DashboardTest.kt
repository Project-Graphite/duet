package com.projectgraphite.duet.ui

import org.junit.Assert.assertEquals
import org.junit.Test

class DashboardTest {
    @Test
    fun theRememberedOrderComesFirstAndNewWidgetsJoinAtTheEnd() {
        assertEquals(listOf("audio", "screen", "files"), arranged(listOf("screen", "audio", "files"), listOf("audio", "gone", "screen"), emptySet()))
        assertEquals(listOf("audio", "files"), arranged(listOf("screen", "audio", "files"), listOf("audio", "screen"), setOf("screen")))
        assertEquals(listOf("screen", "audio"), arranged(listOf("screen", "audio"), emptyList(), emptySet()))
    }

    @Test
    fun movingStopsAtTheEnds() {
        val order = listOf("a", "b", "c")
        assertEquals(listOf("b", "a", "c"), moved(order, "b", -1))
        assertEquals(listOf("a", "c", "b"), moved(order, "b", 1))
        assertEquals(order, moved(order, "a", -1))
        assertEquals(order, moved(order, "c", 1))
        assertEquals(order, moved(order, "missing", 1))
    }
}
