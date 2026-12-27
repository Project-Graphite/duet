package com.projectgraphite.duet.feature.mods

import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ModOutboxTest {
    private val place = ModPlace("agents", with = said("""{"session":"a"}"""))
    private val text = KeptText("pc", "agents", said("""{"act":"say"}"""), "Tag it", about = "session/a", place = place)

    @Test
    fun aKeptTextHasANameOfItsOwn() {
        assertTrue(text.once.length >= 16)
        assertFalse(text.once == KeptText("pc", "agents", text.press, "Tag it").once)
        assertEquals(text, DuetJson.decodeFromString<KeptText>(DuetJson.encodeToString(text)))
    }

    @Test
    fun everyAnswerLeavesItWhereTheLinkSays() {
        val sending = text.copy(standing = Standing.Sending)
        val later = sending.answered(ModAnswer.Value(said("""{"later":"Desk isn't running"}""")), 1_000)
        assertEquals(text.copy(words = "Desk isn't running", notBefore = 6_000), later)
        assertEquals(Standing.Unsure, sending.answered(ModAnswer.Value(said("""{"unsure":true}""")), 0).standing)
        assertEquals(Standing.Sent, sending.answered(ModAnswer.Value(null), 0).standing)
        assertEquals(Standing.Sent, sending.answered(ModAnswer.Value(JsonPrimitive("Sent")), 0).standing)
        assertEquals("Too long", sending.answered(ModAnswer.Refused("Too long"), 0).let { it.words.takeIf { _ -> it.standing == Standing.Failed } })
        listOf(ModAnswer.Lost, ModAnswer.Offline, ModAnswer.Silent).forEach { assertEquals(text, later.answered(it, 0).copy(notBefore = 0)) }
        assertNull(sending.answered(ModAnswer.Lost, 0).words)
    }

    @Test
    fun onlyWhatIsNotWithThePcCanBeTakenBack() {
        assertEquals(listOf(Standing.Waiting, Standing.Failed, Standing.Unsure), Standing.entries.filter { text.copy(standing = it).returns })
    }

    @Test
    fun itStandsInTheViewItWasWrittenInAndInOneAboutTheSame() {
        val about = modView(said("""{"about":"session/a","rows":[]}"""))
        assertTrue(text.standsIn(place, null))
        assertTrue(text.standsIn(ModPlace("agents", "sessions"), about))
        assertFalse(text.standsIn(ModPlace("lamp", "sessions"), about))
        assertFalse(text.copy(about = null, place = null).standsIn(ModPlace("agents", "sessions"), modView(said("""{"rows":[]}"""))))
    }

    @Test
    fun itGoesOnlyToThePcItWasWrittenFor() {
        assertTrue(text.isDue("pc", 0) && text.isOf("pc"))
        assertFalse(text.isDue("other", 0) || text.isOf("other"))
        assertFalse(text.copy(notBefore = 6_000).isDue("pc", 5_999) || text.copy(standing = Standing.Sending).isDue("pc", 0))
    }

    @Test
    fun anOldMessageWaitsForThePersonWhenThereAreSeveralPcs() {
        val old = DuetJson.decodeFromString<OldMessage>("""{"id":1,"session":"\"claude:abc\"","text":"Tag it"}""").kept(listOf("pc", "other"))
        assertEquals(Standing.Unsure, old.standing)
        assertFalse(old.isDue("pc", 0) || old.isDue("", 0))
        assertTrue(old.isOf("pc") && old.isOf("other"))
    }

    @Test
    fun oldMessagesAndTheOldChoiceAreCarriedOver() {
        val old = DuetJson.decodeFromString<List<OldMessage>>("""[{"id":1,"session":"\"claude:abc\"","text":"Tag it","delivery":"Waiting","error":null},{"id":2,"session":"\"claude:abc\"","text":"And this","delivery":"Failed","error":"Gone"},{"id":3,"session":"\"x\"","text":"c","delivery":"Sending"}]""").map { it.kept(listOf("pc")) }
        assertEquals(said("""{"act":"say","session":"claude:abc"}"""), old.first().press)
        assertEquals("session/abc", old.first().about)
        assertEquals(ModPlace("agents", with = said("""{"session":"claude:abc"}""")), old.first().place)
        assertEquals(listOf(Standing.Waiting, Standing.Failed, Standing.Unsure), old.map { it.standing })
        assertEquals("Gone", old[1].words)
        assertEquals(true, carriedNotify(mapOf("beacon.tell" to true, "beacon.offered" to true)::get))
        assertEquals(false, carriedNotify(mapOf("beacon.tell" to false, "beacon.notify" to true)::get))
        assertEquals(true, carriedNotify(mapOf("beacon.finished" to true)::get))
        assertEquals(false, carriedNotify(mapOf("beacon.offered" to true)::get))
        assertNull(carriedNotify(mapOf("beacon.offered" to false)::get))
        assertNull(carriedNotify { null })
    }
}
