package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.ByteArrayOutputStream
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
}
