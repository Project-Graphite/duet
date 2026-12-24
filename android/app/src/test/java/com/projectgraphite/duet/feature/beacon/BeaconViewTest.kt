package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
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

    @Test
    fun aRequestFromASessionInViewOnThePcIsNotUnseen() {
        val view = parse(
            """{"t":"beacon","available":true,"sessions":[{"id":"watched","state":"needs_permission","inView":true},{"id":"away","state":"needs_permission"}],""" +
                """"pending":[{"id":1,"sessionId":"watched","kind":"tool"},{"id":2,"sessionId":"away","kind":"tool"},{"id":3,"kind":"tool"}]}""",
        )
        assertEquals(listOf(true, false), view.sessions.map { it.inView })
        assertEquals(listOf("1", "2", "3"), view.pending.map { it.id })
        assertEquals(listOf("2", "3"), view.unseenPending.map { it.id })
    }

    @Test
    fun aRequestWaitsWhileThePcIsInUse() {
        val view = parse(
            """{"t":"beacon","available":true,"sessions":[{"id":"a","state":"needs_permission","atPc":true},{"id":"b","state":"needs_permission"}],""" +
                """"pending":[{"id":1,"sessionId":"a","kind":"tool"},{"id":2,"sessionId":"b","kind":"tool"}]}""",
        )
        assertEquals(listOf("1", "2"), view.pending.map { it.id })
        assertEquals(listOf("2"), view.unseenPending.map { it.id })
    }

    @Test
    fun statesReadAsWordsWithATone() {
        assertEquals(UiText(R.string.beacon_ask_permission), stateWords("needs_permission"))
        assertEquals(UiText(R.string.beacon_ask_question), stateWords("needs_answer"))
        assertEquals(UiText(R.string.beacon_ask_plan), stateWords("needs_plan_approval"))
        assertEquals(UiText(R.string.beacon_state_stalled), stateWords("stalled"))
        assertEquals(UiText(R.string.beacon_verbatim, listOf("Something new")), stateWords("something_new"))
        assertEquals(AgentTone.Attention, stateTone("needs_answer"))
        assertEquals(AgentTone.Attention, stateTone("stalled"))
        assertEquals(AgentTone.Working, stateTone("working"))
        assertEquals(AgentTone.Done, stateTone("done"))
        assertEquals(AgentTone.Error, stateTone("error"))
        assertEquals(AgentTone.Calm, stateTone("idle"))
        assertTrue(canAcknowledge("done"))
        assertFalse(canAcknowledge("working"))
    }

    @Test
    fun answersNeedEveryQuestionAndKeepTheOptionOrder() {
        val questions = listOf(AgentQuestion("Which?", listOf("A", "B", "C"), multi = true), AgentQuestion("Sure?", listOf("Yes", "No"), multi = false))
        assertEquals(null, answers(questions, mapOf(0 to setOf("C", "A"))))
        assertEquals(mapOf("Which?" to "A, C", "Sure?" to "No"), answers(questions, mapOf(0 to setOf("C", "A"), 1 to setOf("No"))))
    }

    @Test
    fun timesAndGistsAreShort() {
        assertEquals(UiText(R.string.beacon_duration_seconds_tenths, listOf(1.234)), duration(1_234))
        assertEquals(UiText(R.string.beacon_duration_seconds, listOf(45L)), duration(45_000))
        assertEquals(UiText(R.string.beacon_duration_minutes, listOf(3L, 7L)), duration(187_000))
        assertEquals(UiText(R.string.beacon_duration_hours, listOf(2L, 5L)), duration(7_500_000))
        assertEquals(UiText(R.string.beacon_ago_now), ago(1_000, 30_000))
        assertEquals(UiText(R.string.beacon_ago_minutes, listOf(5L)), ago(0, 300_000))
        assertEquals(UiText(R.string.beacon_ago_hours, listOf(2L)), ago(0, 7_200_000))
        assertEquals(UiText(R.string.beacon_ago_days, listOf(3L)), ago(0, 259_200_000))
        val tool = parse("""{"t":"beacon","available":true,"pending":[{"id":1,"kind":"tool","tool":"Bash","preview":"python -m pytest tests
second line"}]}""").pending.single()
        assertEquals(UiText(R.string.beacon_gist_tool, listOf("Bash", "python -m pytest tests")), gist(tool))
        assertEquals(UiText(R.string.beacon_ask_permission), ask(tool))
    }

    @Test
    fun resultsCarryTheDetailAndAPlainError() {
        val detail = parseResult(parseMessage("""{"t":"beaconResult","request":9,"ok":true,"lastMessage":"Done.","steps":[{"kind":"run","label":"Running tests","status":"done","durationMs":1500}]}""")!!.second)
        assertEquals(9, detail.request)
        assertTrue(detail.ok)
        assertEquals("Done.", detail.lastMessage)
        assertEquals(listOf("Running tests"), detail.steps!!.map { it.label })
        assertEquals(1_500L, detail.steps.single().durationMs)
        val refused = parseResult(parseMessage("""{"t":"beaconResult","request":10,"ok":false,"error":"not-running"}""")!!.second)
        assertFalse(refused.ok)
        assertEquals(UiText(R.string.beacon_failure_not_running), failure(refused.error))
        assertEquals(UiText(R.string.beacon_verbatim, listOf("Something odd")), failure("Something odd"))
    }

    @Test
    fun optionalFieldsTheScreenCanUseWhenThePcSendsThem() {
        val view = parse("""{"t":"beacon","available":true,"sessions":[{"id":"s1","project":"duet","branch":"main","lastEventMs":1700000000000}],"pending":[{"id":2,"kind":"tool","createdMs":1700000001000}]}""")
        assertEquals("duet", view.sessions.single().name)
        assertEquals("main", view.sessions.single().branch)
        assertEquals(1_700_000_000_000L, view.sessions.single().lastEventMs)
        assertEquals(1_700_000_001_000L, view.pending.single().createdMs)
    }

    @Test
    fun anAgentInLatticeTakesMessagesAndCanBeStoppedAndShown() {
        val view = parse(
            """{"t":"beacon","available":true,"lattice":true,"pending":[],"sessions":[
                {"id":"codex:one","provider":"codex","state":"working","canMessage":true,"canStop":true,"canShow":true},
                {"id":"codex:two","provider":"codex","state":"working"}],
                "limits":[{"name":"Claude","windows":[{"name":"5 hours","used":140,"resets":1700000000000},{"name":"No value"}]},{"name":"Empty","windows":[]}]}""",
        )
        val (inside, outside) = view.sessions
        assertTrue(view.lattice && inside.takesMessages && inside.canStop && inside.canShow && !inside.canPrompt)
        assertFalse(outside.takesMessages || outside.canStop || outside.canShow)
        val window = view.limits.single().windows.single()
        assertEquals("5 hours", window.name)
        assertEquals(100, window.used)
        assertEquals(1_700_000_000_000L, window.resetsMs)
    }

    @Test
    fun groupsProvidersWithoutRepeatingRequestSessionsOrShowingDismissedSessions() {
        val external = "agent:cursor:" + "x".repeat(100)
        val view = parse(
            """{"t":"beacon","available":true,"sessions":[
                {"id":"legacy","state":"working","lastEventMs":1},
                {"id":"codex:one","provider":"codex","state":"working","lastEventMs":2,"canPrompt":true,"tasksCreated":3,"tasksCompleted":1},
                {"id":"$external","provider":"external","state":"ended","lastEventMs":0},
                {"id":"hidden","provider":"copilot","state":"done","dismissed":true},
                {"id":"needs","provider":"antigravity","state":"needs_permission"}],
                "pending":[{"id":1,"sessionId":"needs","kind":"tool","createdMs":0}]}""",
        )
        val groups = view.sessionSections()
        val working = groups.getValue(SessionSection.Working)
        assertEquals(listOf("Codex", "Claude Code"), working.map { it.providerName })
        assertFalse(working.first().canPrompt)
        assertTrue(working.last().canPrompt)
        assertEquals(1L to 3L, working.first().taskProgress)
        assertEquals("cursor", groups.getValue(SessionSection.Earlier).single().providerName)
        assertEquals(null, groups.getValue(SessionSection.Earlier).single().lastEventMs)
        assertEquals(null, view.pending.single().createdMs)
        assertFalse(groups.containsKey(SessionSection.Attention) || groups.containsKey(SessionSection.Finished))
        assertEquals(4, view.visibleSessions.size)
    }
}
