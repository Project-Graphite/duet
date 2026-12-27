package com.projectgraphite.duet.feature.mods

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ModsMessagesTest {
    private fun mods(line: String) = parseMessage(line)!!.second.decode<ModsState>()

    @Test
    fun messagesAreEncodedAsOnTheWire() {
        assertEquals("""{"v":2,"t":"modsLook"}""", DuetJson.encodeToString(ModsLook()))
        assertEquals("""{"request":2,"key":"helper.away","t":"modPress"}""", DuetJson.encodeToString(ModPress(2, "helper.away")))
    }

    @Test
    fun aPcWithoutModsOffersNoKeys() {
        assertEquals(ModsState(), mods("""{"t":"mods","keys":[]}"""))
        assertNull(mods("""{"t":"mods","keys":[{"id":"helper.lamp","title":"Lamp","icon":"bulb","app":"Helper","tile":false,"running":true,"on":true}]}""").tile)
    }

    @Test
    fun aKeyKeepsItsPlaceWhileItsAppIsClosed() {
        val key = ModKey("helper.away", "Leave", "power", "Helper", tile = true)
        assertEquals(key, mods("""{"t":"mods","keys":[{"id":"helper.away","title":"Leave","icon":"power","app":"Helper","tile":true,"running":false,"on":false}]}""").tile)
        assertEquals(key, DuetJson.decodeFromString<ModKey>(DuetJson.encodeToString(key)))
    }

    @Test
    fun aFailedPressMayComeWithoutWords() {
        assertEquals(ModPressed(3), parseMessage("""{"t":"modPressed","request":3,"ok":false,"text":null}""")!!.second.decode<ModPressed>())
    }

    @Test
    fun whatIsOnTheScreenIsSaidWhole() {
        val views = listOf(ShownView(7, "agents", "sessions", null), ShownView(8, "agents", null, DuetJson.parseToJsonElement("""{"session":"4f2c"}""")))
        assertEquals(
            DuetJson.parseToJsonElement("""{"t":"modsShown","keys":true,"notices":true,"views":[{"id":7,"mod":"agents","widget":"sessions","with":null},{"id":8,"mod":"agents","widget":null,"with":{"session":"4f2c"}}]}"""),
            DuetJson.parseToJsonElement(DuetJson.encodeToString(ModsShown(true, true, views))),
        )
        assertEquals(
            DuetJson.parseToJsonElement("""{"t":"modAsk","request":12,"mod":"agents","what":"press","with":{"answer":4},"text":null,"chosen":{"4/0":["Yes"]},"once":null}"""),
            DuetJson.parseToJsonElement(DuetJson.encodeToString(ModAsk(12, "agents", "press", DuetJson.parseToJsonElement("""{"answer":4}"""), chosen = mapOf("4/0" to listOf("Yes"))))),
        )
    }

    @Test
    fun aPcFromBeforeViewsHasOnlyKeys() {
        assertFalse(mods("""{"t":"mods","keys":[{"id":"a.b","title":"B","icon":null,"app":"A","tile":true,"running":true,"on":false}]}""").speaks)
        val now = mods("""{"t":"mods","v":2,"mods":[{"id":"agents","name":"Agents","icon":"sparkle","state":"trouble","words":"It crashed","new":1,"widgets":[{"id":"waiting","name":"Waiting"},{"id":"sessions","name":"Agents","page":true,"width":4}]}],"keys":[]}""")
        assertTrue(now.speaks)
        assertEquals("It crashed", now.of("agents")!!.trouble)
        assertEquals("sessions", now.of("agents")!!.front!!.id)
        assertEquals("mod:agents:sessions", modPage(now.mods.single(), now.mods.single().front))
        assertEquals("""mod:agents:sessions/{"session":"a/b"}""", modRoute(now.mods.single(), DuetJson.parseToJsonElement("""{"session":"a/b"}""")))
    }

    @Test
    fun anAnswerIsAValueOrASentence() {
        assertNull((modAnswer(parseMessage("""{"t":"modAnswer","request":1}""")!!.second) as ModAnswer.Value).value)
        assertEquals("Gone", (modAnswer(parseMessage("""{"t":"modAnswer","request":1,"error":"Gone"}""")!!.second) as ModAnswer.Refused).why)
    }
}
