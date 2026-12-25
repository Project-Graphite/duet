package com.projectgraphite.duet.feature.mods

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class ModsMessagesTest {
    private fun mods(line: String) = parseMessage(line)!!.second.decode<ModsState>()

    @Test
    fun messagesAreEncodedAsOnTheWire() {
        assertEquals("""{"t":"modsLook"}""", DuetJson.encodeToString(ModsLook()))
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
}