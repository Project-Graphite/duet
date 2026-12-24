package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Test

class AgentTalkTest {
    private fun entry(id: Long, role: String, text: String, at: Long? = id) = TalkEntry(id, role, text, at)

    private fun talk(start: Long, end: Long, vararg entries: TalkEntry, fresh: Boolean = false) = Talk(entries.toList(), start, end, fresh)

    private fun words(rows: List<TalkRow>) = rows.map { row ->
        when (row) {
            is TalkRow.Time -> "time"
            is TalkRow.Said -> (if (row.mine) "me: " else "agent: ") + row.text
            is TalkRow.Worked -> row.steps.joinToString(" + ")
            is TalkRow.Leaving -> "leaving: " + row.message.text
        }
    }

    private fun session(id: String, state: String, inView: Boolean = false, background: Boolean = false, atPc: Boolean = false) =
        AgentSession(id, id, "", "", state, "", "", null, "claude", "", true, false, null, null, inView, background = background, atPc = atPc)

    @Test
    fun partsJoinAtEitherEndAndAnythingElseIsLeftOut() {
        val middle = talk(10, 20, entry(10, "user", "b"))
        assertEquals(listOf("b", "c"), middle.with(talk(20, 30, entry(20, "agent", "c"))).entries.map { it.text })
        assertEquals(listOf("a", "b"), middle.with(talk(0, 10, entry(0, "user", "a"))).entries.map { it.text })
        assertSame(middle, middle.with(talk(40, 50, entry(40, "user", "z"))))
        assertEquals(listOf("new"), middle.with(talk(90, 99, entry(90, "user", "new"), fresh = true)).entries.map { it.text })
        assertEquals(10L, (null as Talk?).with(middle).start)
    }

    @Test
    fun stepsBetweenMessagesBecomeOneRow() {
        val rows = talkRows(talk(0, 9, entry(1, "user", "Fix it"), entry(2, "tool", "Read a"), entry(3, "tool", "Edit a"), entry(4, "agent", "Done"), entry(5, "tool", "Run tests")), emptyList())
        assertEquals(listOf("time", "me: Fix it", "Read a + Edit a", "agent: Done", "Run tests"), words(rows))
    }

    @Test
    fun entriesFromTheSameLineKeepTheirOwnKeys() {
        val rows = talkRows(talk(0, 9, entry(1, "agent", "a"), entry(1, "agent", "b"), entry(2, "agent", "c")), emptyList())
        assertEquals(rows.size, rows.map { it.key }.toSet().size)
    }

    @Test
    fun aLongPauseShowsTheTimeAgain() {
        val hour = 3_600_000L
        val rows = talkRows(talk(0, 9, entry(1, "user", "a", hour), entry(2, "agent", "b", hour + 60_000), entry(3, "user", "c", 3 * hour)), emptyList())
        assertEquals(listOf("time", "me: a", "agent: b", "time", "me: c"), words(rows))
    }

    @Test
    fun aMessageStaysUntilTheConversationShowsIt() {
        val sent = Outgoing(5_000_000, "s", "Also run the tests", Delivery.Sent)
        val said = entry(1, "user", "Fix it", 4_000_000)
        assertEquals(listOf("time", "me: Fix it", "leaving: Also run the tests"), words(talkRows(talk(0, 9, said), listOf(sent))))
        assertEquals(listOf("time", "me: Fix it", "me: Also run the tests"), words(talkRows(talk(0, 9, said, entry(2, "user", "Also run the tests", 5_001_000)), listOf(sent))))
        val old = entry(2, "user", "Also run the tests", 4_000_001)
        assertEquals(1, undelivered(listOf(sent), talk(0, 9, old)).size)
        val failed = sent.copy(delivery = Delivery.Failed)
        assertEquals(1, undelivered(listOf(failed), talk(0, 9, entry(2, "user", "Also run the tests", 5_001_000))).size)
    }

    @Test
    fun aMessageWithoutAnAnswerIsDroppedOnceTheConversationShowsIt() {
        val unsure = Outgoing(5_000_000, "s", "Also run the tests", Delivery.Unsure)
        assertEquals(1, undelivered(listOf(unsure), talk(0, 9, entry(1, "user", "Fix it", 4_000_000))).size)
        assertEquals(0, undelivered(listOf(unsure), talk(0, 9, entry(2, "user", "Also run the tests", 5_001_000))).size)
    }

    @Test
    fun onlyATurnThatJustEndedIsWorthTelling() {
        val before = mapOf("a" to "working", "b" to "needs_permission", "c" to "idle", "d" to "working", "e" to "working", "f" to "working")
        val now = listOf(session("a", "done"), session("b", "error"), session("c", "done"), session("d", "done", inView = true), session("e", "done", background = true), session("f", "working"), session("new", "done"))
        assertEquals(listOf("a", "b"), turnsEnded(before, now).map { it.id })
    }

    @Test
    fun aTurnThatEndsWhileThePcIsInUseIsToldOnceNobodyIsThere() {
        val atThePc = listOf(session("a", "done", atPc = true), session("b", "working", atPc = true))
        assertEquals(emptyList<String>(), turnsEnded(mapOf("a" to "working", "b" to "working"), atThePc).map { it.id })
        val held = statesTold(mapOf("a" to "working", "b" to "working"), atThePc)
        val away = listOf(session("a", "done"), session("b", "done"))
        assertEquals(listOf("a", "b"), turnsEnded(held, away).map { it.id })
        val told = statesTold(held, away)
        assertEquals(emptyList<String>(), turnsEnded(told, away).map { it.id })
        assertEquals(emptyList<String>(), turnsEnded(statesTold(told, atThePc.take(1)), away.take(1)).map { it.id })
    }

    @Test
    fun aTurnThatWasAcknowledgedAtThePcIsNotTold() {
        val held = statesTold(mapOf("a" to "working"), listOf(session("a", "done", atPc = true)))
        assertEquals(emptyList<String>(), turnsEnded(statesTold(held, listOf(session("a", "idle", atPc = true))), listOf(session("a", "idle"))).map { it.id })
    }

    @Test
    fun theConversationArrivesWithTheResult() {
        val talk = parseResult(parseMessage("""{"t":"beaconResult","request":4,"ok":true,"start":12,"end":80,"fresh":true,"entries":[{"id":12,"role":"user","text":"Hi","at":1700000000000},{"id":30,"role":"agent","text":"Hello"},{"role":"tool"}]}""")!!.second).talk!!
        assertEquals(listOf("user", "agent"), talk.entries.map { it.role })
        assertNull(talk.entries.last().at)
        assertTrue(talk.fresh && talk.start == 12L && talk.end == 80L)
        assertNull(parseResult(parseMessage("""{"t":"beaconResult","request":4,"ok":false,"error":"no-transcript"}""")!!.second).talk)
    }

    @Test
    fun thePcOffersAgentsAndFoldersToStartIn() {
        val beacon = parseBeacon(parseMessage("""{"t":"beacon","available":true,"sessions":[{"id":"c1","provider":"codex","canContinue":true}],"pending":[],"agents":["claude","codex"],"folders":["C:\\Work\\duet\\",5]}""")!!.second)
        assertTrue(beacon.canStart && beacon.sessions.single().takesMessages && !beacon.sessions.single().canPrompt)
        assertEquals("duet", beacon.folders.single().name)
        assertTrue(!parseBeacon(parseMessage("""{"t":"beacon","available":true,"sessions":[],"pending":[]}""")!!.second).canStart)
    }
}
