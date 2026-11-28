package com.projectgraphite.duet.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PhoneNumbersTest {
    @Test
    fun onlyPlusAndDigitsAreDialled() {
        assertEquals("+441234567890", dialable("+44 (123) 456-78.90"))
        assertEquals("5551234", dialable("555 1234"))
        assertNull(dialable("*#06#"))
        assertNull(dialable("**21*5551234#"))
        assertNull(dialable("*#*#4636#*#*"))
        assertNull(dialable("555,1234"))
        assertNull(dialable("12+34"))
        assertNull(dialable(""))
        assertNull(dialable("1".repeat(21)))
    }

    @Test
    fun theRateLimitSlidesOverTheWindow() {
        val limit = RateLimit(3, 60_000)
        assertTrue(limit.allow(0))
        assertTrue(limit.allow(10))
        assertTrue(limit.allow(20))
        assertFalse(limit.allow(59_999))
        assertTrue(limit.allow(60_000))
        limit.reset()
        assertTrue(limit.allow(60_001))
    }

    @Test
    fun pageCursorsRoundTripAndOrderTies() {
        val cursor = PageCursor(1_000, 0, 42)
        val parsed = PageCursor.parse(cursor.toString())!!
        assertEquals(1_000, parsed.date)
        assertEquals(42, parsed.id)
        assertNull(PageCursor.parse("1000:42"))
        assertNull(PageCursor.parse("a:0:1"))
        assertTrue(cursor.before(999, 0, 99))
        assertTrue(cursor.before(1_000, 0, 41))
        assertFalse(cursor.before(1_000, 0, 42))
        assertTrue(cursor.before(1_000, 1, 99))
        assertFalse(PageCursor(1_000, 1, 5).before(1_000, 0, 1))
    }
}