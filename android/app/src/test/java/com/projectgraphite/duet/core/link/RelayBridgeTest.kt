package com.projectgraphite.duet.core.link

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.IOException
import java.io.OutputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException
import java.net.URI
import java.security.MessageDigest
import java.util.Base64

class RelayBridgeTest {
    private val room = "0".repeat(64)

    @Test
    fun cleartextRelayAddressesAreLimitedToLoopbackAndTheDebugEmulator() {
        listOf("wss://relay.example", "ws://localhost:8787", "ws://127.0.0.2", "ws://[::1]").forEach {
            assertNotNull(it, relayAddress(it, false))
        }
        listOf("", "http://localhost", "ws://relay.example", "wss://relay.example:99999",
            "wss://user@relay.example", "wss://relay.example?unexpected", "ws://10.0.2.2:8787").forEach {
            assertNull(it, relayAddress(it, false))
        }
        assertNotNull(relayAddress("ws://10.0.2.2:8787", true))
        assertNull(relayAddress("ws://10.0.2.3:8787", true))
    }

    @Test(timeout = 10_000)
    fun bridgeWaitsForReadyAndSplicesBytesBothWays() = runBlocking {
        server().use { relay ->
            server().use { tlsPort ->
                val bridge = RelayBridge()
                val pipe = RelayBridge.Pipe("paired-pc")
                val job = async(Dispatchers.IO) { bridge.bridge(address(relay), room, tlsPort.localPort, pipe) }
                try {
                    relay.accept().use { peer ->
                        val source = upgrade(peer)
                        tlsPort.soTimeout = 200
                        assertThrows(SocketTimeoutException::class.java) { tlsPort.accept().close() }
                        peer.getOutputStream().frame(0x81, "{\"ready\":true}".toByteArray())
                        tlsPort.soTimeout = 2_000
                        tlsPort.accept().use { local ->
                            local.soTimeout = 2_000
                            assertEquals(pipe, bridge.pipe(local.port))
                            val inbound = byteArrayOf(22, 3, 3, 0, 3, 1, 2, 3)
                            peer.getOutputStream().frame(0x82, inbound)
                            assertArrayEquals(inbound, local.getInputStream().readNBytes(inbound.size))
                            val outbound = byteArrayOf(22, 3, 3, 0, 2, 9, 8)
                            local.getOutputStream().write(outbound)
                            assertEquals(2, source.readUnsignedByte() and 15)
                            assertArrayEquals(outbound, source.maskedPayload())
                            job.cancelAndJoin()
                            assertEquals(-1, local.getInputStream().read())
                            assertEquals(-1, source.read())
                            assertNull(bridge.pipe(local.port))
                        }
                    }
                } finally {
                    job.cancel()
                }
            }
        }
    }

    @Test(timeout = 10_000)
    fun clientMasksAndSplitsWritesAndReadsFragmentedBinary() = runBlocking {
        server().use { relay ->
            val bytes = ByteArray(72_000) { (it % 251).toByte() }
            val client = async(Dispatchers.IO) {
                Socket().use {
                    val ws = RelayWebSocket(it, address(relay), room)
                    ws.awaitReady()
                    ws.output.write(bytes)
                    ws.input.readNBytes(4)
                }
            }
            relay.accept().use { peer ->
                val source = upgrade(peer)
                val sink = peer.getOutputStream()
                sink.frame(0x01, "{\"ready\":".toByteArray())
                sink.frame(0x89, byteArrayOf(42))
                sink.frame(0x80, "true}".toByteArray())
                assertEquals(0x8a, source.readUnsignedByte())
                assertArrayEquals(byteArrayOf(42), source.maskedPayload())
                val received = ByteArrayOutputStream()
                repeat(3) {
                    assertEquals(0x82, source.readUnsignedByte())
                    val payload = source.maskedPayload()
                    assertTrue(payload.size <= 32 * 1024)
                    received.write(payload)
                }
                assertArrayEquals(bytes, received.toByteArray())
                sink.frame(0x02, byteArrayOf(1, 2))
                sink.frame(0x80, byteArrayOf(3, 4))
            }
            assertArrayEquals(byteArrayOf(1, 2, 3, 4), client.await())
        }
    }

    @Test(timeout = 10_000)
    fun relayCloseIsEchoedAndLocalCloseSendsNormalClosure() = runBlocking {
        server().use { relay ->
            val client = async(Dispatchers.IO) {
                Socket().use {
                    val ws = RelayWebSocket(it, address(relay), room)
                    ws.awaitReady()
                    assertEquals(-1, ws.input.read())
                }
                Socket().use {
                    val ws = RelayWebSocket(it, address(relay), room)
                    ws.awaitReady()
                    ws.output.close()
                }
            }
            relay.accept().use { peer ->
                val source = upgrade(peer)
                peer.getOutputStream().frame(0x81, "{\"ready\":true}".toByteArray())
                peer.getOutputStream().frame(0x88, byteArrayOf(0x03, 0xe9.toByte()))
                assertEquals(0x88, source.readUnsignedByte())
                assertArrayEquals(byteArrayOf(0x03, 0xe9.toByte()), source.maskedPayload())
            }
            relay.accept().use { peer ->
                val source = upgrade(peer)
                peer.getOutputStream().frame(0x81, "{\"ready\":true}".toByteArray())
                assertEquals(0x88, source.readUnsignedByte())
                assertArrayEquals(byteArrayOf(0x03, 0xe8.toByte()), source.maskedPayload())
            }
            client.await()
        }
    }

    @Test(timeout = 10_000)
    fun binaryBeforeReadyFailsTheHandshake() = runBlocking {
        server().use { relay ->
            val client = async(Dispatchers.IO) {
                Socket().use {
                    val ws = RelayWebSocket(it, address(relay), room)
                    val failure = assertThrows(IOException::class.java, ws::awaitReady)
                    assertEquals("Invalid relay ready message", failure.message)
                }
            }
            relay.accept().use {
                upgrade(it)
                it.getOutputStream().frame(0x82, byteArrayOf(1, 2))
            }
            client.await()
        }
    }

    @Test(timeout = 10_000)
    fun aRelayThatKeepsPingingCannotHoldTheReadyWaitPastItsDeadline() = runBlocking {
        server().use { relay ->
            val client = async(Dispatchers.IO) {
                Socket().use {
                    val ws = RelayWebSocket(it, address(relay), room)
                    assertThrows(SocketTimeoutException::class.java) { ws.awaitReady(600) }
                    assertTrue(it.isClosed)
                }
            }
            relay.accept().use { peer ->
                upgrade(peer)
                try {
                    while (true) {
                        peer.getOutputStream().frame(0x89, byteArrayOf(1))
                        Thread.sleep(100)
                    }
                } catch (closed: IOException) {
                }
            }
            client.await()
        }
    }

    @Test(timeout = 10_000)
    fun aReadyFragmentWithNoPayloadFailsTheHandshake() = runBlocking {
        server().use { relay ->
            val client = async(Dispatchers.IO) {
                Socket().use {
                    val ws = RelayWebSocket(it, address(relay), room)
                    val failure = assertThrows(IOException::class.java, ws::awaitReady)
                    assertEquals("Invalid relay ready message", failure.message)
                }
            }
            relay.accept().use {
                upgrade(it)
                it.getOutputStream().frame(0x01, ByteArray(0))
            }
            client.await()
        }
    }

    private fun server() = ServerSocket(0, 1, InetAddress.getByName("127.0.0.1")).apply { soTimeout = 2_000 }

    private fun address(relay: ServerSocket) = URI("ws://127.0.0.1:${relay.localPort}/")

    private fun upgrade(peer: Socket): DataInputStream {
        peer.soTimeout = 2_000
        val source = DataInputStream(peer.getInputStream())
        val request = StringBuilder()
        while (!request.endsWith("\r\n\r\n")) request.append(source.readUnsignedByte().toChar())
        val lines = request.lines()
        assertEquals("GET /v1/room/$room?role=phone HTTP/1.1", lines.first())
        val key = lines.first { it.startsWith("Sec-WebSocket-Key: ") }.substringAfter(": ")
        val accept = Base64.getEncoder().encodeToString(
            MessageDigest.getInstance("SHA-1").digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").toByteArray()),
        )
        peer.getOutputStream().write(("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n" +
            "Connection: Upgrade\r\nSec-WebSocket-Accept: $accept\r\n\r\n").toByteArray())
        return source
    }

    private fun OutputStream.frame(header: Int, payload: ByteArray) {
        write(header)
        write(payload.size)
        write(payload)
    }

    private fun DataInputStream.maskedPayload(): ByteArray {
        val length = readUnsignedByte()
        assertTrue(length and 0x80 != 0)
        val size = if ((length and 0x7f) == 126) readUnsignedShort() else length and 0x7f
        val mask = ByteArray(4).also { readFully(it) }
        return ByteArray(size).also {
            readFully(it)
            for (i in it.indices) it[i] = (it[i].toInt() xor mask[i % 4].toInt()).toByte()
        }
    }
}
