package com.projectgraphite.duet.core.relay

import com.projectgraphite.duet.core.protocol.DuetJson
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.DataInputStream
import java.io.IOException
import java.net.Socket
import java.security.MessageDigest
import java.security.Signature
import java.util.Base64
import java.util.concurrent.Callable
import java.util.concurrent.Executors
import java.util.concurrent.Future

class RelayLineTest {
    private fun FakeRelay.calling(waits: Boolean = false): Future<RelayLine> = Executors.newSingleThreadExecutor().run {
        submit(Callable { RelayLine.open(Socket("127.0.0.1", server.localPort).apply { soTimeout = 5_000 }, peer).apply { call(key, waits) } }).also { shutdown() }
    }

    private fun refusal(work: Future<RelayLine>) = assertThrows(Exception::class.java) { work.get() }.cause

    @Test(timeout = 10_000)
    fun aCallProvesTheKeyWaitsForThePcAndCarriesBytesBothWays() = FakeRelay().use { relay ->
        val calling = relay.calling(waits = true)
        relay.answer().use { line ->
            line.tell("""{"t":"challenge","v":1,"nonce":"n1"}""")
            val call = DuetJson.decodeFromString<RelayCall>(String(line.next().second))
            assertEquals(relay.peer.device, call.to)
            assertEquals(MessageDigest.getInstance("SHA-256").digest(relay.keys.public.encoded).joinToString("") { "%02x".format(it) }, call.device)
            val proven = Signature.getInstance("SHA256withECDSA").run {
                initVerify(relay.keys.public)
                update("duet-relay-1\n${relay.peer.host}\nn1\ncall\n${call.to}".toByteArray())
                verify(Base64.getDecoder().decode(call.proof))
            }
            assertTrue(proven)
            line.tell("""{"t":"waiting"}""")
            line.send(9, byteArrayOf(7))
            assertEquals(10 to 7, line.next().let { (opcode, payload) -> opcode to payload.single().toInt() })
            line.tell("""{"t":"joined"}""")
            val joined = calling.get()
            for (size in listOf(1, 125, 126, 65_535, 65_536, 200_000)) {
                val bytes = ByteArray(size) { (it * 31).toByte() }
                joined.output.write(bytes)
                assertArrayEquals(bytes, line.next().second)
                Thread { line.send(2, bytes) }.start()
                assertArrayEquals(bytes, ByteArray(size).also(DataInputStream(joined.input)::readFully))
            }
            line.send(8, byteArrayOf(0x0f, 0xa3.toByte()))
            assertEquals(-1, joined.input.read())
        }
    }

    @Test(timeout = 10_000)
    fun aCallThatMayNotWaitEndsWhenThePcIsAway() = FakeRelay().use { relay ->
        val calling = relay.calling()
        relay.answer().use { line ->
            line.tell("""{"t":"challenge","v":1,"nonce":"n1"}""")
            line.next()
            line.tell("""{"t":"waiting"}""")
            assertTrue(refusal(calling) is IOException)
        }
    }

    @Test(timeout = 10_000)
    fun refusalsAndUnreadableAnswersAreConnectionErrors() = FakeRelay().use { relay ->
        for (challenge in listOf("""{"t":"challenge","v":2,"nonce":"n1"}""", """{"t":"challenge","v":"new"}""", "[]", """{"t":"refused","reason":"unknown-device"}""")) {
            val calling = relay.calling()
            relay.answer().use { line ->
                line.tell(challenge)
                assertTrue(refusal(calling) is IOException)
            }
        }
    }

    @Test
    fun onlyPlainHostsAndFullDeviceIdsAreUsed() {
        val device = "ab".repeat(32)
        assertEquals(
            listOf(true, true, true, false, false, false, false),
            listOf("relay.example.net" to device, "127.0.0.1:8443" to device, "a" to device, "relay.example.net/x" to device, "relay.example.net:99999" to device, "a\r\nb" to device, "relay.example.net" to "ab")
                .map { (host, id) -> RelayPeer(host, id).valid },
        )
    }
}
