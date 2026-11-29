package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory

class SessionTest {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val session = Session(SSLSocketFactory.getDefault().createSocket() as SSLSocket, ByteArrayOutputStream(), "7f3c", RouteKind.WiFi, scope)

    @After
    fun stop() = scope.cancel()

    @Test
    fun aCauseRecordedBeforeTheCloseWinsOverTheReadError() {
        session.record("service stop")
        session.finish()
        session.close("read error SocketException: Socket closed")
        assertEquals("service stop", session.endedBy)
    }

    @Test
    fun aDeliberateCloseRecordsItsCauseFirst() {
        session.close("replaced by a new session")
        session.close("read error SocketException: Socket closed")
        assertEquals("replaced by a new session", session.endedBy)
    }

    @Test
    fun aReplacedSessionOwnsItsStreamsSoTheyCanBeClosedWhileTheNewSessionsAreKept() {
        val closed = mutableListOf<String>()
        fun stream(name: String) = Stream(ByteArrayInputStream(ByteArray(0)), ByteArrayOutputStream(), Closeable { closed += name })
        val replacement = Session(SSLSocketFactory.getDefault().createSocket() as SSLSocket, ByteArrayOutputStream(), "7f3c", RouteKind.WiFi, scope)
        val oldScreen = stream("old")
        val newScreen = stream("new")
        val streams = mapOf(oldScreen to session, newScreen to replacement)
        streams.ownedBy(session).forEach { it.close("replaced by a new session") }
        assertEquals(setOf(oldScreen), streams.ownedBy(session))
        assertEquals(listOf("old"), closed)
    }

    @Test
    fun cancellingPipesEndsTheOutstandingBridgeAndFreesThePipeSlot() {
        val started = CountDownLatch(1)
        val ended = CountDownLatch(1)
        session.openPipe("a".repeat(64)) {
            try {
                started.countDown()
                awaitCancellation()
            } finally {
                ended.countDown()
            }
        }
        assertTrue(session.hasPipe)
        assertTrue(started.await(2, TimeUnit.SECONDS))
        session.cancelPipes()
        assertTrue(ended.await(2, TimeUnit.SECONDS))
        val deadline = System.nanoTime() + 2_000_000_000L
        while (session.hasPipe && System.nanoTime() < deadline) Thread.sleep(10)
        assertFalse(session.hasPipe)
    }
}
