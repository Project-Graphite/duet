package com.projectgraphite.duet.core

import org.junit.Assert.assertEquals
import org.junit.Test

class LinkStatusTest {
    private val waiting = LinkFacts(
        running = true, stayAvailable = true, paired = true, pairing = false, connecting = false, connected = false, overBluetooth = false,
        reconnecting = false, disconnectedOn = null, localNetwork = true, bluetoothReady = false, nearbyAllowed = true,
    )

    @Test
    fun connectedOnlyWithAnOpenSession() {
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting))
        assertEquals("Connected · Wi-Fi", linkStatus(waiting.copy(connected = true)).label)
        assertEquals("Connected · Bluetooth", linkStatus(waiting.copy(connected = true, overBluetooth = true)).label)
        assertEquals(LinkStatus(LinkState.Connecting), linkStatus(waiting.copy(connecting = true)))
        assertEquals(LinkStatus(LinkState.Reconnecting), linkStatus(waiting.copy(reconnecting = true)))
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
    fun actionsSayWhyTheyAreUnavailable() {
        assertEquals(null, LinkStatus(LinkState.Connected, "Wi-Fi").unavailable)
        assertEquals("Waiting for your PC", LinkStatus(LinkState.Waiting).unavailable)
        assertEquals("Couldn't connect: Wi-Fi is off", LinkStatus(LinkState.CouldNotConnect, "Wi-Fi is off").unavailable)
    }
}
