package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.relay.FakeRelay
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.net.InetAddress
import java.net.ServerSocket
import java.net.SocketTimeoutException
import java.security.KeyStore
import java.util.Base64
import javax.net.SocketFactory
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManagerFactory

class AwayRelayTest {
    private val loopback = InetAddress.getByName("127.0.0.1")
    private val bridge = AwayBridge()
    private val pipe = AwayBridge.Pipe("paired-pc")

    private fun CoroutineScope.bridging(relay: FakeRelay, tls: ServerSocket, vararg endpoints: AwayEndpoint) = async(Dispatchers.IO) {
        bridge.bridge(
            SocketFactory.getDefault(), InetAddress::getAllByName, endpoints.toList(), Base64.getEncoder().encodeToString(ByteArray(32)), tls.localPort, pipe,
            relay = AwayBridge.Relay(relay.peer, false, InetAddress::getAllByName) { relay.key },
        )
    }

    private fun certified(): SSLContext {
        val store = File.createTempFile("relay", ".p12").apply { delete() }
        try {
            val keytool = File(System.getProperty("java.home"), "bin/keytool").path
            val made = ProcessBuilder(
                keytool, "-genkeypair", "-alias", "relay", "-keyalg", "EC", "-groupname", "secp256r1", "-dname", "CN=localhost", "-ext", "san=dns:localhost",
                "-storetype", "PKCS12", "-keystore", store.path, "-storepass", "relay-test",
            ).start().waitFor()
            assertEquals(0, made)
            val keys = KeyStore.getInstance("PKCS12").apply { store.inputStream().use { load(it, "relay-test".toCharArray()) } }
            return SSLContext.getInstance("TLS").apply {
                init(
                    KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm()).apply { init(keys, "relay-test".toCharArray()) }.keyManagers,
                    TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm()).apply { init(keys) }.trustManagers, null,
                )
            }
        } finally {
            store.delete()
        }
    }

    @Test(timeout = 30_000)
    fun aRelayWithACertificateCarriesTheSessionToo() {
        val usual = SSLContext.getDefault()
        val certified = certified()
        SSLContext.setDefault(certified)
        try {
            carriesTheSession(FakeRelay(certified))
        } finally {
            SSLContext.setDefault(usual)
        }
    }

    @Test(timeout = 10_000)
    fun theRelayCarriesTheSessionWhenNoAddressAnswers() = carriesTheSession(FakeRelay())

    private fun carriesTheSession(fake: FakeRelay) = runBlocking {
        fake.use { relay ->
            ServerSocket(0, 1, loopback).use { tls ->
                val closed = ServerSocket(0, 1, loopback).use { it.localPort }
                val job = bridging(relay, tls, AwayEndpoint(loopback.hostAddress, closed))
                relay.answer().use { line ->
                    line.tell("""{"t":"challenge","v":1,"nonce":"n1"}""")
                    line.next()
                    line.tell("""{"t":"joined"}""")
                    assertEquals("DUA1", line.next().second.also { assertEquals(93, it.size) }.copyOfRange(0, 4).toString(Charsets.US_ASCII))
                    line.send(2, byteArrayOf(1, 22, 3))
                    tls.accept().use { local ->
                        assertArrayEquals(byteArrayOf(22, 3), local.getInputStream().readNBytes(2))
                        assertEquals(pipe, bridge.pipe(local.port))
                        assertTrue(pipe.relayed)
                        local.getOutputStream().write(byteArrayOf(9, 8))
                        assertArrayEquals(byteArrayOf(9, 8), line.next().second)
                        job.cancelAndJoin()
                        assertEquals(-1, local.getInputStream().read())
                    }
                }
            }
        }
    }

    @Test(timeout = 10_000)
    fun aDirectAnswerIsPreferredToTheRelay() = runBlocking {
        FakeRelay().use { relay ->
            ServerSocket(0, 1, loopback).use { pc ->
                ServerSocket(0, 1, loopback).use { tls ->
                    val job = bridging(relay, tls, AwayEndpoint(loopback.hostAddress, pc.localPort))
                    pc.accept().use { direct ->
                        direct.getInputStream().readNBytes(93)
                        direct.getOutputStream().write(1)
                        tls.accept().use {
                            assertFalse(pipe.relayed)
                            relay.server.soTimeout = 1_000
                            assertThrows(SocketTimeoutException::class.java) { relay.answer() }
                        }
                        job.cancelAndJoin()
                    }
                }
            }
        }
    }
}
