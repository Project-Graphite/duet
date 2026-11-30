package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import org.junit.Assert.assertEquals
import org.junit.Test

class AwayChoiceTest {
    @Test
    fun aPcValueIsStoredUnlessThePhoneChoseAnotherValueOffline() {
        val endpoints = listOf("home.example.net:47824", "[2001:db8::10]:47824")
        assertEquals(AwayChoice(true) to false, AwayChoice().received(true))
        assertEquals(AwayChoice(false, endpoints) to false, AwayChoice(true, endpoints).received(false))
        assertEquals(AwayChoice(false, endpoints, pending = true) to true, AwayChoice(false, endpoints, pending = true).received(true))
        assertEquals(AwayChoice(true, endpoints) to false, AwayChoice(true, endpoints, pending = true).received(true))
    }

    @Test
    fun endpointsAreUsableOnlyWhileAwayIsOnForThatPc() {
        assertEquals(emptyList<AwayEndpoint>(), AwayChoice(false, listOf("home.example.net")).dialEndpoints())
        assertEquals(emptyList<AwayEndpoint>(), AwayChoice(true).dialEndpoints())
        assertEquals(listOf(AwayEndpoint("home.example.net", 47824)), AwayChoice(true, listOf("home.example.net")).dialEndpoints())
    }

    @Test
    fun savedChoicesPreserveAdvertisedEndpointsAndDefaultMissingEndpointsToEmpty() {
        val choice = AwayChoice(true, listOf("home.example.net", "203.0.113.7:48500"), pending = true)
        assertEquals(choice, DuetJson.decodeFromString<AwayChoice>(DuetJson.encodeToString(choice)))
        assertEquals(AwayChoice(true, pending = true), DuetJson.decodeFromString<AwayChoice>("""{"on":true,"pending":true}"""))
    }
}
