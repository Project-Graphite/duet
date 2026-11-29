package com.projectgraphite.duet.core

import org.junit.Assert.assertEquals
import org.junit.Test

class LinkStatusTest {
    private val waiting = LinkFacts(
        running = true, stayAvailable = true, paired = true, pairing = false, connecting = false, route = null,
        reconnecting = false, disconnectedOn = null, localNetwork = true, bluetoothReady = false, nearbyAllowed = true,
    )

    @Test
    fun connectedOnlyWithAnOpenSession() {
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting))
        assertEquals("Connected · Wi-Fi", linkStatus(waiting.copy(route = RouteKind.WiFi)).label)
        assertEquals("Connected · Bluetooth", linkStatus(waiting.copy(route = RouteKind.Bluetooth)).label)
        assertEquals(LinkStatus(LinkState.Connecting), linkStatus(waiting.copy(connecting = true)))
        assertEquals(LinkStatus(LinkState.Reconnecting), linkStatus(waiting.copy(reconnecting = true)))
    }

    @Test
    fun relayShowsAwayAndKeepsControlActionsAvailable() {
        val status = linkStatus(waiting.copy(route = RouteKind.Relay, localNetwork = false, awayEnabled = true))
        assertEquals("Connected · Away", status.label)
        assertEquals("Over the internet. Audio, phone screen, camera and files need the same network.", status.detail)
        assertEquals(null, status.unavailable)
        assertEquals("Needs the same network", status.localUnavailable)
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting.copy(localNetwork = false, nearbyAllowed = false, awayEnabled = true)))
    }

    @Test
    fun everyOtherStateHasItsOwnWordAndReason() {
        assertEquals(LinkStatus(LinkState.NotPaired), linkStatus(waiting.copy(paired = false)))
        assertEquals(LinkStatus(LinkState.Pairing), linkStatus(waiting.copy(paired = false, pairing = true)))
        assertEquals("Disconnected on this phone", linkStatus(waiting.copy(disconnectedOn = DisconnectedOn.Phone)).label)
        assertEquals("Disconnected on the PC", linkStatus(waiting.copy(disconnectedOn = DisconnectedOn.Pc)).label)
        assertEquals(LinkStatus(LinkState.Stopped), linkStatus(waiting.copy(running = false, stayAvailable = false)))
        assertEquals(LinkStatus(LinkState.CouldNotConnect, "Duet's service stopped"), linkStatus(waiting.copy(running = false)))
        assertEquals(LinkStatus(LinkState.CouldNotConnect, "Nearby devices is off"), linkStatus(waiting.copy(nearbyAllowed = false)))
        assertEquals(LinkStatus(LinkState.CouldNotConnect, "Wi-Fi is off"), linkStatus(waiting.copy(localNetwork = false)))
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting.copy(localNetwork = false, bluetoothReady = true)))
    }

    @Test
    fun statusLineNamesTheStateOnce() {
        listOf(
            waiting to "Waiting for your PC",
            waiting.copy(route = RouteKind.WiFi) to "Connected · Wi-Fi",
            waiting.copy(route = RouteKind.Bluetooth) to "Connected · Bluetooth",
            waiting.copy(connecting = true) to "Connecting…",
            waiting.copy(reconnecting = true) to "Reconnecting…",
            waiting.copy(paired = false) to "Not paired",
            waiting.copy(paired = false, pairing = true) to "Pairing…",
            waiting.copy(disconnectedOn = DisconnectedOn.Phone) to "Disconnected on this phone",
            waiting.copy(disconnectedOn = DisconnectedOn.Pc) to "Disconnected on the PC",
            waiting.copy(running = false, stayAvailable = false) to "Stopped",
            waiting.copy(running = false) to "Couldn't connect",
            waiting.copy(nearbyAllowed = false) to "Couldn't connect",
            waiting.copy(localNetwork = false) to "Couldn't connect",
        ).forEach { (facts, line) -> assertEquals(line, linkStatus(facts).label) }
    }

    @Test
    fun actionsSayWhyTheyAreUnavailable() {        assertEquals(null, LinkStatus(LinkState.Connected, "Wi-Fi").unavailable)
        assertEquals("Waiting for your PC", LinkStatus(LinkState.Waiting).unavailable)
        assertEquals("Couldn't connect: Wi-Fi is off", LinkStatus(LinkState.CouldNotConnect, "Wi-Fi is off").unavailable)
    }
}
