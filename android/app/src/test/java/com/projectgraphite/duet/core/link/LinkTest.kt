package com.projectgraphite.duet.core.link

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
        assertEquals(null, streamRefusal(bridged = false, disconnected = false, sessionPc = "7f3c", pcId = "7f3c"))
        assertEquals("no-session", streamRefusal(bridged = false, disconnected = false, sessionPc = null, pcId = "7f3c"))
        assertEquals("no-session", streamRefusal(bridged = false, disconnected = false, sessionPc = "a1b2", pcId = "7f3c"))
        assertEquals("disconnected", streamRefusal(bridged = false, disconnected = true, sessionPc = null, pcId = "7f3c"))
        assertEquals("needs-wifi", streamRefusal(bridged = true, disconnected = false, sessionPc = "7f3c", pcId = "7f3c"))
    }

    @Test
    fun transfersNeedTheLiveSessionButNotWiFi() {
        assertEquals(null, transferRefusal(disconnected = false, sessionPc = "7f3c", pcId = "7f3c"))
        assertEquals("disconnected", transferRefusal(disconnected = true, sessionPc = "7f3c", pcId = "7f3c"))
        assertEquals("no-session", transferRefusal(disconnected = false, sessionPc = null, pcId = "7f3c"))
        assertEquals("no-session", transferRefusal(disconnected = false, sessionPc = "a1b2", pcId = "7f3c"))
    }
}
