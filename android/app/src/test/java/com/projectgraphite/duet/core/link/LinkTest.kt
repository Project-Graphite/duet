package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress

class LinkTest {
    @Test
    fun pairingCodeIsShownInTwoGroups() {
        assertEquals("093 705", PendingPairing("7f3c", "DESKTOP-AMR", "093705").formattedCode)
    }

    @Test
    fun onlyNearbyPeersAreAccepted() {
        listOf("192.168.1.20", "10.0.0.5", "172.16.4.1", "169.254.10.1", "fe80::1").forEach {
            assertTrue(it, InetAddress.getByName(it).isNearby())
        }
        listOf("8.8.8.8", "100.64.0.1", "172.32.0.1", "2001:db8::1", "fd00::1", "127.0.0.1", "::1").forEach {
            assertFalse(it, InetAddress.getByName(it).isNearby())
        }
    }

    @Test
    fun aStreamNeedsACurrentSessionWithTheSamePc() {
        assertEquals(null, streamRefusal(route = RouteKind.WiFi, type = "screen", disconnected = false, sessionPc = "7f3c", pcId = "7f3c"))
        assertEquals("no-session", streamRefusal(route = RouteKind.WiFi, type = "screen", disconnected = false, sessionPc = null, pcId = "7f3c"))
        assertEquals("no-session", streamRefusal(route = RouteKind.WiFi, type = "screen", disconnected = false, sessionPc = "a1b2", pcId = "7f3c"))
        assertEquals("disconnected", streamRefusal(route = RouteKind.WiFi, type = "screen", disconnected = true, sessionPc = null, pcId = "7f3c"))
        assertEquals("needs-wifi", streamRefusal(route = RouteKind.Bluetooth, type = "screen", disconnected = false, sessionPc = "7f3c", pcId = "7f3c"))
    }

    @Test
    fun transfersNeedTheLiveSessionButNotWiFi() {
        assertEquals(null, transferRefusal(route = RouteKind.Bluetooth, disconnected = false, sessionPc = "7f3c", pcId = "7f3c"))
        assertEquals("disconnected", transferRefusal(route = RouteKind.Bluetooth, disconnected = true, sessionPc = "7f3c", pcId = "7f3c"))
        assertEquals("no-session", transferRefusal(route = RouteKind.Bluetooth, disconnected = false, sessionPc = null, pcId = "7f3c"))
        assertEquals("no-session", transferRefusal(route = RouteKind.Bluetooth, disconnected = false, sessionPc = "a1b2", pcId = "7f3c"))
    }

    @Test
    fun relayRefusesPairingDiscoveryTransfersAndLocalStreams() {
        assertEquals("needs-local", relayOpeningRefusal("pair"))
        assertEquals("needs-local", relayOpeningRefusal("discover"))
        assertEquals(null, relayOpeningRefusal("hello"))
        assertEquals("needs-local", transferRefusal(RouteKind.Relay, false, "7f3c", "7f3c"))
        listOf("screen", "audio", "camera").forEach { type ->
            assertEquals("needs-wifi", streamRefusal(RouteKind.Relay, type, false, "7f3c", "7f3c"))
            assertEquals("needs-local", relayPipeRefusal(type))
        }
    }

    @Test
    fun relayAllowsOnlyTheNamedStreamAndRequiresItsLiveSession() {
        assertEquals(setOf("pcScreen"), AWAY_STREAMS)
        assertEquals(null, relayPipeRefusal("pcScreen"))
        assertEquals(null, streamRefusal(RouteKind.Relay, "pcScreen", false, "7f3c", "7f3c"))
        assertEquals("no-session", streamRefusal(RouteKind.Relay, "pcScreen", false, "a1b2", "7f3c"))

        val allowed = setOf("harness")
        assertEquals(null, relayPipeRefusal("harness", allowed))
        assertEquals(null, streamRefusal(RouteKind.Relay, "harness", false, "7f3c", "7f3c", allowed))
        assertEquals("needs-wifi", streamRefusal(RouteKind.Relay, "harness", false, "7f3c", "7f3c"))
    }

    @Test
    fun relayRetryDelayStopsGrowingAtFiveMinutes() {
        assertEquals(listOf(5_000L, 15_000L, 30_000L, 60_000L, 300_000L, 300_000L), (0..5).map(::relayRetryDelay))
    }

    @Test
    fun aSessionBoundStreamIsAcceptedOnAMatchingRelayPipeAndRefusedOnBluetoothOrAWrongSession() {
        assertEquals(null, streamAdmission(RouteKind.Relay, "pcScreen", true, true, RouteKind.Relay, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", streamAdmission(RouteKind.Relay, "pcScreen", true, false, RouteKind.Relay, false, "7f3c", "7f3c"))
        assertEquals("no-session", streamAdmission(RouteKind.Relay, "pcScreen", true, true, RouteKind.Relay, false, "a1b2", "7f3c"))
        assertEquals("needs-wifi", streamAdmission(RouteKind.Relay, "screen", true, true, RouteKind.Relay, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", streamAdmission(RouteKind.Bluetooth, "pcScreen", true, false, RouteKind.Bluetooth, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", streamAdmission(RouteKind.WiFi, "pcScreen", true, false, RouteKind.Relay, false, "7f3c", "7f3c"))
        assertEquals(null, streamAdmission(RouteKind.WiFi, "pcScreen", true, false, RouteKind.WiFi, false, "7f3c", "7f3c"))
    }

    @Test
    fun aDisconnectMadeOnThePcNeverStopsThePhoneFromWaitingInTheRelayRoom() {
        assertEquals(null, disconnectRefusal(false, false, RouteKind.Relay, false))
        assertEquals("disconnected", disconnectRefusal(true, false, RouteKind.Relay, true))
        assertEquals("disconnected", disconnectRefusal(true, true, RouteKind.Relay, false))
        assertEquals(null, disconnectRefusal(true, true, RouteKind.Relay, true))
        assertEquals("disconnected", disconnectRefusal(true, true, RouteKind.WiFi, false))
        assertEquals(null, disconnectRefusal(true, false, RouteKind.WiFi, true))
    }
}
