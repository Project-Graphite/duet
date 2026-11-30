package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import org.junit.Assert.assertEquals
import org.junit.Test

class AwayChoiceTest {
    @Test
    fun thePhoneDialsOnlyWhenThePcHasAwayOnAndThePhoneAgrees() {
        assertEquals(listOf(false, false, false, true), listOf(AwayChoice(), AwayChoice(dial = false), AwayChoice(true, dial = false), AwayChoice(true)).map { it.dials })
        assertEquals(emptyList<AwayEndpoint>(), AwayChoice(true, listOf("home.example.net"), dial = false).dialEndpoints())
    }

    @Test
    fun endpointsAreUsableOnlyWhileAwayIsOnForThatPc() {
        assertEquals(emptyList<AwayEndpoint>(), AwayChoice(false, listOf("home.example.net")).dialEndpoints())
        assertEquals(emptyList<AwayEndpoint>(), AwayChoice(true).dialEndpoints())
        assertEquals(listOf(AwayEndpoint("home.example.net", 47824)), AwayChoice(true, listOf("home.example.net")).dialEndpoints())
    }

    @Test
    fun savedChoicesPreserveAdvertisedEndpointsAndDefaultMissingEndpointsToEmpty() {
        val choice = AwayChoice(true, listOf("home.example.net", "203.0.113.7:48500"), dial = false)
        assertEquals(choice, DuetJson.decodeFromString<AwayChoice>(DuetJson.encodeToString(choice)))
        assertEquals(AwayChoice(true), DuetJson.decodeFromString<AwayChoice>("""{"on":true,"pending":true}"""))
    }
}
