package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenOutboxTest {
    @Test
    fun coalescesMovesAndFractionalScrollWithoutReorderingButtonTransitions() {
        val outbox = PcScreenOutbox()
        val entry = PcScreenOutbox.Entry()
        outbox.offer("down", "left", 0.2f, 0.3f, 0f, 0f)
        outbox.offer("move", "left", 0.3f, 0.3f, 0f, 0f)
        outbox.offer("move", "left", 0.5f, 0.3f, 0f, 0f)
        outbox.offer("up", "left", 0.5f, 0.3f, 0f, 0f)
        outbox.offer(null, "left", 0.5f, 0.3f, 0.125f, -0.25f)
        outbox.offer(null, "left", 0.5f, 0.3f, 0.125f, -0.125f)
        assertTrue(outbox.take(entry))
        assertEquals("down", entry.action)
        assertEquals(0.2f, entry.x, 0f)
        assertTrue(outbox.take(entry))
        assertEquals("move", entry.action)
        assertEquals(0.5f, entry.x, 0f)
        assertTrue(outbox.take(entry))
        assertEquals("up", entry.action)
        assertTrue(outbox.take(entry))
        assertEquals(0.25f, entry.dx, 0f)
        assertEquals(-0.375f, entry.dy, 0f)
        assertFalse(outbox.take(entry))
    }
}
