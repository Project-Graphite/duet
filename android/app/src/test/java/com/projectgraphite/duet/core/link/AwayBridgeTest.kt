package com.projectgraphite.duet.core.link

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test
import java.net.InetAddress
import java.net.ServerSocket
import java.net.SocketTimeoutException
import java.util.Base64
import javax.net.SocketFactory

class AwayBridgeTest {
    @Test(timeout = 10_000)
    fun bridgeTriesEndpointsInOrderWaitsForAckAndSplicesBytesBothWays() = runBlocking {
        val loopback = InetAddress.getByName("127.0.0.1")
        ServerSocket(0, 1, loopback).use { first ->
            ServerSocket(0, 1, loopback).use { next ->
                ServerSocket(0, 1, loopback).use { tls ->
                    first.soTimeout = 2_000
                    next.soTimeout = 2_000
                    tls.soTimeout = 200
                    val bridge = AwayBridge()
                    val pipe = AwayBridge.Pipe("paired-pc")
                    val job = async(Dispatchers.IO) {
                        bridge.bridge(
                            SocketFactory.getDefault(), InetAddress::getAllByName,
                            listOf(AwayEndpoint(loopback.hostAddress, first.localPort), AwayEndpoint(loopback.hostAddress, next.localPort)),
                            Base64.getEncoder().encodeToString(ByteArray(32)), tls.localPort, pipe,
                        )
                    }
                    try {
                        val refused = first.accept().use { peer ->
                            peer.soTimeout = 2_000
                            peer.getInputStream().readNBytes(93)
                        }
                        next.accept().use { peer ->
                            peer.soTimeout = 2_000
                            val input = peer.getInputStream()
                            val preface = input.readNBytes(93)
                            assertEquals(93, refused.size)
                            assertEquals(93, preface.size)
                            assertEquals("DUA1", preface.copyOfRange(0, 4).toString(Charsets.US_ASCII))
                            assertFalse(refused.copyOfRange(13, 29).contentEquals(preface.copyOfRange(13, 29)))
                            assertThrows(SocketTimeoutException::class.java) { tls.accept().close() }
                            val inbound = byteArrayOf(22, 3, 3, 0, 3, 1, 2, 3)
                            peer.getOutputStream().write(byteArrayOf(1) + inbound)
                            tls.soTimeout = 2_000
                            tls.accept().use { local ->
                                local.soTimeout = 2_000
                                assertEquals(pipe, bridge.pipe(local.port))
                                assertArrayEquals(inbound, local.getInputStream().readNBytes(inbound.size))
                                val outbound = byteArrayOf(22, 3, 3, 0, 2, 9, 8)
                                local.getOutputStream().write(outbound)
                                assertArrayEquals(outbound, input.readNBytes(outbound.size))
                                job.cancelAndJoin()
                                assertEquals(-1, local.getInputStream().read())
                                assertEquals(-1, input.read())
                                assertNull(bridge.pipe(local.port))
                            }
                        }
                    } finally {
                        job.cancel()
                    }
                }
            }
        }
    }
}
