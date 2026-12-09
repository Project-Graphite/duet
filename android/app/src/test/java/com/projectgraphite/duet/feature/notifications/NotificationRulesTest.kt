package com.projectgraphite.duet.feature.notifications

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class NotificationRulesTest {
    @Test
    fun aWindowInsideOneDayContainsItsStartAndExcludesItsEnd() {
        assertTrue(inQuietHours(9 * 60, 9, 17))
        assertTrue(inQuietHours(16 * 60 + 59, 9, 17))
        assertFalse(inQuietHours(17 * 60, 9, 17))
        assertFalse(inQuietHours(8 * 60 + 59, 9, 17))
    }

    @Test
    fun aWindowThatCrossesMidnightCoversBothSides() {
        assertTrue(inQuietHours(22 * 60, 22, 7))
        assertTrue(inQuietHours(0, 22, 7))
        assertTrue(inQuietHours(6 * 60 + 59, 22, 7))
        assertFalse(inQuietHours(7 * 60, 22, 7))
        assertFalse(inQuietHours(12 * 60, 22, 7))
    }

    @Test
    fun equalStartAndEndMeansNoQuietTime() {
        assertFalse(inQuietHours(0, 8, 8))
        assertFalse(inQuietHours(8 * 60, 8, 8))
    }

    @Test
    fun keywordsAreSplitTrimmedAndDeduplicated() {
        assertEquals(listOf("promo", "Verification Code"), parseKeywords(" promo, Verification Code ;PROMO\n,, "))
        assertEquals(emptyList<String>(), parseKeywords("  ,\n"))
    }

    @Test
    fun keywordsAreCappedInCountAndLength() {
        assertEquals(MAX_KEYWORDS, parseKeywords((1..MAX_KEYWORDS + 20).joinToString(",") { "word$it" }).size)
        assertEquals(MAX_KEYWORD_LENGTH, parseKeywords("x".repeat(MAX_KEYWORD_LENGTH + 40)).single().length)
    }

    @Test
    fun aKeywordMatchesTitleOrTextIgnoringCase() {
        val keywords = listOf("promo", "code")
        assertTrue(mentionsKeyword(keywords, "Big PROMO today", ""))
        assertTrue(mentionsKeyword(keywords, "Bank", "Your Code is 1234"))
        assertFalse(mentionsKeyword(keywords, "Bank", "Your balance"))
        assertFalse(mentionsKeyword(emptyList(), "Bank", "Your code"))
    }
}
