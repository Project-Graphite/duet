package com.projectgraphite.duet.core.link

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException
import kotlin.concurrent.thread
import kotlin.random.Random

class SpliceTest {
    private val server = ServerSocket(0, 4, InetAddress.getLoopbackAddress())
    private val pc = Socket(server.inetAddress, server.localPort).apply { soTimeout = 5_000 }
    private val pcEnd = server.accept()
    private val phone = Socket(server.inetAddress, server.localPort).apply { soTimeout = 5_000 }
    private val phoneEnd = server.accept()

    private fun startSplicing(linger: Long) = thread {
        runCatching {
            runBlocking(Dispatchers.IO) { splice(pcEnd.getInputStream(), pcEnd.getOutputStream(), phoneEnd.getInputStream(), phoneEnd.getOutputStream(), linger) }
        }
    }

    @After
    fun close() {
        listOf(pc, pcEnd, phone, phoneEnd, server).forEach { it.close() }
    }

    @Test
    fun bytesArriveIntactInBothDirections() {
        startSplicing(60_000)
        val upstream = Random(1).nextBytes(256 * 1024)
        val downstream = Random(2).nextBytes(256 * 1024)
        val writers = listOf(
            thread { pc.getOutputStream().write(upstream) },
            thread { phone.getOutputStream().write(downstream) },
        )
        assertArrayEquals(upstream, phone.getInputStream().readNBytes(upstream.size))
        assertArrayEquals(downstream, pc.getInputStream().readNBytes(downstream.size))
        writers.forEach { it.join(5_000) }
    }

    @Test
    fun bluetoothSideEndingClosesTheLocalSideAtOnce() {
        val splicing = startSplicing(60_000)
        pc.getOutputStream().write(7)
        assertEquals(7, phone.getInputStream().read())
        pc.close()
        assertEquals(-1, phone.getInputStream().read())
        splicing.join(5_000)
        assertFalse(splicing.isAlive)
    }

    @Test
    fun localSideEndingDeliversEverythingAndWaitsForTheBluetoothSide() {
        val splicing = startSplicing(60_000)
        val reply = Random(3).nextBytes(256 * 1024)
        thread {
            phone.getOutputStream().write(reply)
            phone.close()
        }
        assertArrayEquals(reply, pc.getInputStream().readNBytes(reply.size))
        pc.soTimeout = 500
        assertThrows(SocketTimeoutException::class.java) { pc.getInputStream().read() }
        assertTrue(splicing.isAlive)
        pc.close()
        splicing.join(5_000)
        assertFalse(splicing.isAlive)
    }

    @Test
    fun localSideEndingClosesTheBluetoothSideAfterTheLinger() {
        val splicing = startSplicing(300)
        val started = System.nanoTime()
        phone.close()
        assertEquals(-1, pc.getInputStream().read())
        assertTrue(System.nanoTime() - started >= 250_000_000)
        splicing.join(5_000)
        assertFalse(splicing.isAlive)
    }
}
