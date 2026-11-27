package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class BeaconViewTest {
    private fun parse(line: String) = parseBeacon(parseMessage(line)!!.second)

    @Test
    fun offeredWhenAvailableOrForAReasonOtherThanOff() {
        assertTrue(parse("""{"t":"beacon","available":true,"sessions":[],"pending":[]}""").offered)
        assertTrue(parse("""{"t":"beacon","available":false,"reason":"not-running"}""").offered)
        assertFalse(parse("""{"t":"beacon","available":false,"reason":"off"}""").offered)
    }

    @Test
    fun untrustedTextIsCappedAndCleaned() {
        val long = "x".repeat(10_000)
        val view = parse(
            """{"t":"beacon","available":true,"sessions":[{"id":"s1","title":"$long","state":"idle\u0007","lastMessage":"a\nb"}],""" +
                """"pending":[{"id":7,"sessionId":"s1","kind":"tool","tool":"Bash","preview":"$long"},{"kind":"tool"},""" +
                """{"id":8,"kind":"question","questions":[{"question":"Which?","options":["A","B",3]}]}]}""",
        )
        assertEquals(120, view.sessions.single().title.length)
        assertEquals("idle", view.sessions.single().state)
        assertEquals("a\nb", view.sessions.single().lastMessage)
        assertEquals(listOf("7", "8"), view.pending.map { it.id })
        assertEquals("\"s1\"", view.pending.first().sessionId)
        assertEquals(4_000, view.pending.first().preview.length)
        assertEquals(listOf("A", "B"), view.pending.last().questions.single().options)
    }
}
