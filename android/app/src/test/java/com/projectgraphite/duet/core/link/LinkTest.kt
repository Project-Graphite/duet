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
        assertEquals("093 705", PendingPairing("7f3c", "DESKTOP-EXAMPLE", "093705").formattedCode)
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
        assertEquals(null, streamAdmission(RouteKind.WiFi, false, false, RouteKind.WiFi, false, "7f3c", "7f3c"))
        assertEquals("no-session", streamAdmission(RouteKind.WiFi, false, false, null, false, null, "7f3c"))
        assertEquals("no-session", streamAdmission(RouteKind.WiFi, false, false, RouteKind.WiFi, false, "a1b2", "7f3c"))
        assertEquals("disconnected", streamAdmission(RouteKind.WiFi, false, false, null, true, null, "7f3c"))
        assertEquals("needs-wifi", streamAdmission(RouteKind.Bluetooth, false, false, RouteKind.Bluetooth, false, "7f3c", "7f3c"))
    }

    @Test
    fun localTransfersNeedTheLiveSessionAndCanUseBluetooth() {
        assertEquals(null, transferRefusal(RouteKind.Bluetooth, false, RouteKind.Bluetooth, false, "7f3c", "7f3c"))
        assertEquals("disconnected", transferRefusal(RouteKind.Bluetooth, false, RouteKind.Bluetooth, true, "7f3c", "7f3c"))
        assertEquals("no-session", transferRefusal(RouteKind.Bluetooth, false, null, false, null, "7f3c"))
        assertEquals("no-session", transferRefusal(RouteKind.Bluetooth, false, RouteKind.Bluetooth, false, "a1b2", "7f3c"))
    }

    @Test
    fun awayRefusesPairingDiscoveryAndUpdatePipes() {
        assertEquals("needs-local", awayOpeningRefusal("pair"))
        assertEquals("needs-local", awayOpeningRefusal("discover"))
        assertEquals(null, awayOpeningRefusal("hello"))
        assertEquals("needs-local", awayPipeRefusal(RouteKind.Away, "appUpdateGet", true, true))
    }

    @Test
    fun onlyKnownAndWantedFeaturesCanOpenPipesOverAway() {
        listOf("pcScreen", "pcAudio", "screen", "audio", "camera", "filePut", "fileGet", "fsPut", "fsGet", "mediaGet").forEach {
            assertEquals(null, awayPipeRefusal(RouteKind.Away, it, true, true))
        }
        assertEquals("unsupported", awayPipeRefusal(RouteKind.Away, "unknown", false, true))
        assertEquals("unavailable", awayPipeRefusal(RouteKind.Away, "pcScreen", true, false))
        assertEquals("needs-stream-route", awayPipeRefusal(RouteKind.WiFi, "screen", true, true))
    }

    @Test
    fun awayOnlyUsesAMeteredNetworkWhenAllowed() {
        assertTrue(awayAllowed(onMetered = true, metered = true))
        assertTrue(awayAllowed(onMetered = false, metered = false))
        assertFalse(awayAllowed(onMetered = false, metered = true))
    }

    @Test
    fun awayRetryDelayStopsGrowingAtFiveMinutes() {
        assertEquals(listOf(5_000L, 15_000L, 30_000L, 60_000L, 300_000L, 300_000L), (0..5).map(::awayRetryDelay))
    }

    @Test
    fun awayStreamsRequireAMatchingPipeAndLiveSession() {
        assertEquals(null, streamAdmission(RouteKind.Away, true, true, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals(null, streamAdmission(RouteKind.Away, false, true, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", streamAdmission(RouteKind.Away, true, false, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals("needs-wifi", streamAdmission(RouteKind.Away, false, false, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals("no-session", streamAdmission(RouteKind.Away, true, true, RouteKind.Away, false, "a1b2", "7f3c"))
        assertEquals("needs-stream-route", streamAdmission(RouteKind.Bluetooth, true, false, RouteKind.Bluetooth, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", streamAdmission(RouteKind.WiFi, true, false, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals(null, streamAdmission(RouteKind.WiFi, true, false, RouteKind.WiFi, false, "7f3c", "7f3c"))
    }

    @Test
    fun awayTransfersRequireAMatchingPipeAndLiveSession() {
        assertEquals(null, transferRefusal(RouteKind.Away, true, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", transferRefusal(RouteKind.Away, false, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals("needs-stream-route", transferRefusal(RouteKind.WiFi, false, RouteKind.Away, false, "7f3c", "7f3c"))
        assertEquals("no-session", transferRefusal(RouteKind.Away, true, RouteKind.Away, false, "a1b2", "7f3c"))
    }

    @Test
    fun aDisconnectMadeOnThePcNeverStopsThePhoneFromDiallingAway() {
        assertEquals(null, disconnectRefusal(false, false, RouteKind.Away, false))
        assertEquals("disconnected", disconnectRefusal(true, false, RouteKind.Away, true))
        assertEquals("disconnected", disconnectRefusal(true, true, RouteKind.Away, false))
        assertEquals(null, disconnectRefusal(true, true, RouteKind.Away, true))
        assertEquals("disconnected", disconnectRefusal(true, true, RouteKind.WiFi, false))
        assertEquals(null, disconnectRefusal(true, false, RouteKind.WiFi, true))
    }
}
