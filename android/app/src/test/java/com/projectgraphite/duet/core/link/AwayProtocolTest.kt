package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress
import java.security.MessageDigest
import java.util.Base64

class AwayProtocolTest {
    @Test
    fun controlPrefaceMatchesTheSharedVector() {
        val hash = MessageDigest.getInstance("SHA-256").digest(ByteArray(32) { it.toByte() })
        val packet = awayPreface(Base64.getEncoder().encodeToString(hash), null, "e895355ee46d7dab38abb070dbcc0f64bc5c8d1e3589e35ce47491c01139a344".chunked(2).map { it.toInt(16).toByte() }.toByteArray(), 1700000000, ByteArray(16) { (it + 16).toByte() })
        assertEquals(93, packet.size)
        assertEquals(
            "4455413100000000006553f100101112131415161718191a1b1c1d1e1fe895355ee46d7dab38abb070dbcc0f64bc5c8d1e3589e35ce47491c01139a344cc0facbf31baf14776be99b637c6fc618eebb1450629992c32ef20bd08840b25",
            packet.joinToString("") { "%02x".format(it) },
        )
    }

    @Test
    fun pipePrefaceUsesTheAnnouncedIdAndKindOne() {
        val packet = awayPreface(Base64.getEncoder().encodeToString(ByteArray(32)), "A1".repeat(32), ByteArray(32), 1700000000, ByteArray(16))
        assertEquals(1, packet[4].toInt())
        assertEquals("a1".repeat(32), packet.copyOfRange(29, 61).joinToString("") { "%02x".format(it) })
    }

    @Test
    fun controlPrefacesCarryTheGivenIdAndDifferWhenTheIdDiffers() {
        val token = Base64.getEncoder().encodeToString(ByteArray(32))
        val first = awayPreface(token, null, ByteArray(32) { 1 }, 1700000000, ByteArray(16))
        val second = awayPreface(token, null, ByteArray(32) { 2 }, 1700000000, ByteArray(16))
        assertEquals(0, first[4].toInt())
        assertEquals(List(32) { 1.toByte() }, first.copyOfRange(29, 61).toList())
        assertFalse(first.copyOfRange(29, 61).contentEquals(second.copyOfRange(29, 61)))
    }

    @Test
    fun awayMessagesUseTheSharedWireFields() {
        val id = "ab".repeat(32)
        assertEquals(AwayPipe(id, "fileGet"), DuetJson.decodeFromString<AwayPipe>("""{"t":"awayPipe","id":"$id","for":"fileGet"}"""))
        assertEquals(
            """{"id":"$id","reason":"unavailable","t":"awayPipeRefused"}""",
            DuetJson.encodeToString(AwayPipeRefused(id, "unavailable")),
        )
        assertEquals(
            AwayEndpoints(listOf("home.example.net:47824")),
            DuetJson.decodeFromString<AwayEndpoints>("""{"t":"awayEndpoints","endpoints":["home.example.net:47824"]}"""),
        )
    }

    @Test
    fun endpointsKeepThePcsOrderAndUseTheDefaultPortWhenOmitted() {
        assertEquals(
            listOf(
                AwayEndpoint("home.example.net", 47824),
                AwayEndpoint("203.0.113.7", 48500),
                AwayEndpoint("2001:db8::10", 47824),
                AwayEndpoint("2001:db8::11", 48501),
            ),
            awayEndpoints(listOf("home.example.net", "203.0.113.7:48500", "2001:db8::10", "[2001:db8::11]:48501")),
        )
    }

    @Test
    fun malformedEndpointsAreSkipped() {
        assertEquals(
            listOf(AwayEndpoint("valid.example", 65535)),
            awayEndpoints(listOf(
                "", "tcp://example.net", "user@example.net", "example.net/path", "example.net?query", "example.net#fragment",
                "example.net:", "example.net:0", "example.net:65536", "example.net:abc", "[2001:db8::10", "valid.example:65535",
            )),
        )
    }

    @Test
    fun aHostileListIsBoundedAndKeepsTheFirstValidEntries() {
        val hundreds = (1..500).map { "host$it.example:47824" }
        assertEquals(hundreds.take(AWAY_MAX_ENDPOINTS).map { AwayEndpoint(it.substringBefore(':'), 47824) }, awayEndpoints(hundreds))
        assertEquals(listOf(AwayEndpoint("ok.example", 47824)), awayEndpoints(listOf("a".repeat(256) + ".example", "ok.example")))
    }

    @Test
    fun loopbackLinkLocalWildcardAndMulticastAddressesAreNeverDialled() {
        listOf("127.0.0.1", "::1", "169.254.1.1", "fe80::1", "0.0.0.0", "224.0.0.1", "ff02::1").forEach {
            assertFalse(it, InetAddress.getByName(it).awayDialable())
        }
        listOf("203.0.113.7", "192.168.1.20", "2001:db8::10").forEach {
            assertTrue(it, InetAddress.getByName(it).awayDialable())
        }
    }
}
