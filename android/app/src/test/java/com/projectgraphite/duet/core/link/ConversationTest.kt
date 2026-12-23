package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.protocol.Hello
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayOutputStream
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory

class ConversationTest {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    @After
    fun stop() = scope.cancel()

    private inner class Connection(route: RouteKind) {
        private val output = ByteArrayOutputStream()
        val session = Session(SSLSocketFactory.getDefault().createSocket() as SSLSocket, output, "7f3c", route, scope)

        fun lines(): List<String> = runBlocking {
            session.finish()
            session.sent.join()
            output.toString(Charsets.UTF_8.name()).lines().dropLast(1)
        }
    }

    private fun hello(session: String?, pcId: String = "7f3c") = Hello(v = 1, pcId = pcId, pcName = "PC", token = "token", session = session)

    @Test(timeout = 10_000)
    fun whatThePcDidNotReceiveIsSentAgainInOrderAfterTheWelcome() {
        val wifi = Connection(RouteKind.WiFi)
        val away = Connection(RouteKind.Away)
        val conversation = Conversation("7f3c", "one", wifi.session)
        listOf("1", "2", "3").forEach(conversation::enqueue)
        assertTrue(conversation.hold(wifi.session))
        assertNull(conversation.session)
        conversation.enqueue("4")
        conversation.move(away.session, 2) { "welcome $it" }
        conversation.enqueue("5")
        assertEquals(listOf("1", "2", "3"), wifi.lines())
        assertEquals(listOf("welcome 0", "3", "4", "5"), away.lines())
        assertEquals(RouteKind.Away, conversation.route)
    }

    @Test(timeout = 10_000)
    fun onlyCountedMessagesFromTheCurrentConnectionAreReportedBack() {
        val wifi = Connection(RouteKind.WiFi)
        val away = Connection(RouteKind.Away)
        val conversation = Conversation("7f3c", "one", wifi.session)
        listOf("battery", "ping", "clipboard", "received", "pace").forEach { assertTrue(conversation.accept(wifi.session, it)) }
        conversation.move(away.session, 0) { "welcome $it" }
        assertFalse(conversation.accept(wifi.session, "battery"))
        conversation.tell()
        assertTrue(conversation.accept(away.session, "battery"))
        conversation.tell()
        conversation.tell()
        assertEquals(listOf("welcome 2", """{"count":3,"t":"received"}"""), away.lines())
    }

    @Test
    fun aConversationContinuesOnlyForItsOwnPcAndIdAndNotAfterItEnded() {
        val conversation = Conversation("7f3c", "one", Connection(RouteKind.WiFi).session)
        assertTrue(conversation.continues(hello("one")))
        assertFalse(conversation.continues(hello("two")))
        assertFalse(conversation.continues(hello(null)))
        assertFalse(conversation.continues(hello("one", pcId = "other")))
        conversation.close()
        assertFalse(conversation.continues(hello("one")))
    }

    @Test
    fun aConversationThatLostKeptMessagesStartsOver() {
        val wifi = Connection(RouteKind.WiFi)
        val conversation = Conversation("7f3c", "one", wifi.session)
        val long = "x".repeat(1024 * 1024 - 1)
        repeat(4) { conversation.enqueue(long) }
        assertTrue(conversation.continues(hello("one")))
        conversation.confirm(1)
        conversation.enqueue(long)
        assertTrue(conversation.continues(hello("one")))
        conversation.enqueue(long)
        assertFalse(conversation.continues(hello("one")))
        assertFalse(conversation.hold(wifi.session))
    }

    @Test
    fun aPcThatDoesNotOfferToKeepTheConversationIsNeverHeld() {
        val wifi = Connection(RouteKind.WiFi)
        val conversation = Conversation("7f3c", null, wifi.session)
        conversation.enqueue("1")
        assertFalse(conversation.hold(wifi.session))
        assertFalse(conversation.continues(hello(null)))
    }
}
