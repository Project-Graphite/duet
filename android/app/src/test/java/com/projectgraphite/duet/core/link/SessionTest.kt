package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.cancel
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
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
        val replaced = Conversation("7f3c", null, session)
        val streams = mapOf(oldScreen to replaced, newScreen to Conversation("7f3c", null, replacement))
        streams.ownedBy(replaced).forEach { it.close("replaced by a new session") }
        assertEquals(setOf(oldScreen), streams.ownedBy(replaced))
        assertEquals(listOf("old"), closed)
    }

    @Test(timeout = 10_000)
    fun cancellingOnePipesTypeFreesItsIdAndLeavesOtherTypesRunning() = runBlocking {
        val started = CountDownLatch(1)
        val ended = CountDownLatch(1)
        val files = session.openPipe("b".repeat(64), "fileGet") { awaitCancellation() }!!
        val screen = session.openPipe("a".repeat(64), "pcScreen") {
            try {
                started.countDown()
                awaitCancellation()
            } finally {
                ended.countDown()
            }
        }!!
        assertTrue(started.await(2, TimeUnit.SECONDS))
        assertNull(session.openPipe("a".repeat(64), "fileGet") { error("duplicate pipe started") })
        session.cancelPipes("pcScreen")
        assertTrue(ended.await(2, TimeUnit.SECONDS))
        screen.join()
        assertNotNull(session.openPipe("a".repeat(64), "pcScreen") { awaitCancellation() })
        assertFalse(files.isCancelled)
        session.finish()
        files.join()
        assertTrue(files.isCancelled)
    }

    @Test
    fun aPipeMatchesOnlyItsAnnouncedTypePcAndExactControlSession() {
        val replacement = Session(SSLSocketFactory.getDefault().createSocket() as SSLSocket, ByteArrayOutputStream(), "7f3c", RouteKind.Away, scope)
        val pipe = AwayBridge.Pipe("7f3c", "fileGet", session)
        assertTrue(pipe.matches("fileGet", "7f3c", session))
        assertFalse(pipe.matches("filePut", "7f3c", session))
        assertFalse(pipe.matches("fileGet", "other", session))
        assertFalse(pipe.matches("fileGet", "7f3c", replacement))
        assertFalse(pipe.matches("fileGet", "7f3c", null))
        assertFalse(AwayBridge.Pipe("7f3c").matches("fileGet", "7f3c", session))
    }

    @Test(timeout = 10_000)
    fun pipeDialsAreLimitedPerMinuteAndTheWindowSlides() = runBlocking {
        val minute = TimeUnit.MINUTES.toNanos(1)
        repeat(AWAY_MAX_PIPE_DIALS_PER_MINUTE) { session.openPipe("%064x".format(it), "fileGet", it.toLong()) { }!!.join() }
        assertNull(session.openPipe("f".repeat(64), "fileGet", minute - 1) { error("dial over the limit started") })
        assertNotNull(session.openPipe("f".repeat(64), "fileGet", minute + 1) { })
        session.finish()
    }

    @Test(timeout = 10_000)
    fun aFloodOfPipesIsBoundedPerSession() = runBlocking {
        val pipes = (0 until AWAY_MAX_PIPES).map { session.openPipe("%064x".format(it), "fileGet") { awaitCancellation() } }
        assertTrue(pipes.all { it != null })
        assertNull(session.openPipe("f".repeat(64), "fileGet") { error("pipe over the limit started") })
        pipes.first()!!.cancel()
        pipes.first()!!.join()
        assertNotNull(session.openPipe("f".repeat(64), "fileGet") { awaitCancellation() })
        session.finish()
    }
}
