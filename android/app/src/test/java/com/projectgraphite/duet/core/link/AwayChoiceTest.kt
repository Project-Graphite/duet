package com.projectgraphite.duet.core.link

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AwayChoiceTest {
    @Test
    fun aPcValueIsStoredUnlessThePhoneChoseAnotherValueOffline() {
        assertEquals(AwayChoice(true, "wss://relay.example") to false, AwayChoice().received(true, "wss://relay.example"))
        assertEquals(AwayChoice(false, "wss://relay.example") to false, AwayChoice(true, "wss://relay.example").received(false, null))
        assertEquals(AwayChoice(false, "wss://b.example", pending = true) to true, AwayChoice(false, "wss://a.example", pending = true).received(true, "wss://b.example"))
        assertEquals(AwayChoice(true, "wss://a.example") to false, AwayChoice(true, "wss://a.example", pending = true).received(true, null))
    }

    @Test
    fun anAddressIsUsableOnlyWhileAwayIsOnForThatPc() {
        assertNull(AwayChoice(false, "wss://relay.example").address())
        assertNull(AwayChoice(true, "").address())
        assertEquals("relay.example", AwayChoice(true, "wss://relay.example").address()?.host)
    }
}
