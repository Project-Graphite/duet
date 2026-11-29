package com.projectgraphite.duet.core

import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlinx.serialization.json.JsonPrimitive

class SharedSettingsTest {
    private val stored = mutableMapOf<String, String>()
    private val sent = mutableListOf<String>()
    private val settings = SharedSettings({ stored[it] }, { id, value -> stored[id] = value }, { sent += it; true }).apply {
        declare(
            listOf(
                toggle("audio.silencePhone", "Silence the phone while the PC plays", Owner.Phone, true),
                toggle("clipboard.sync", "Keep both clipboards in sync", Owner.Pc, true),
                pick("screen.fps", "Smoothness", choice("auto", "Auto"), choice("auto", "Auto"), choice(60, "60"), choice(120, "120")),
            ),
        )
    }

    private fun receive(line: String) = parseMessage(line)!!.let { (type, body) -> settings.receive(type, body) }

    @Test
    fun defaultsApplyUntilSomethingIsStored() {
        assertTrue(settings.isOn("audio.silencePhone"))
        assertEquals(JsonPrimitive("auto"), settings.value("screen.fps"))
    }

    @Test
    fun thePcsValuesAreKeptAndCheckedAgainstTheTable() {
        receive("""{"t":"settings","values":{"clipboard.sync":false,"screen.fps":120,"audio.silencePhone":false,"unknown":1}}""")
        assertFalse(settings.isOn("clipboard.sync"))
        assertEquals(JsonPrimitive(120), settings.value("screen.fps"))
        assertTrue(settings.isOn("audio.silencePhone"))
        receive("""{"t":"settings","values":{"screen.fps":75,"clipboard.sync":"yes"}}""")
        assertEquals(JsonPrimitive(120), settings.value("screen.fps"))
        assertFalse(settings.isOn("clipboard.sync"))
        assertEquals("false", stored["clipboard.sync"])
    }

    @Test
    fun thePcCanChangeWhatThePhoneOwnsAndGetsTheValuesBack() {
        receive("""{"t":"setSetting","id":"audio.silencePhone","value":false}""")
        assertFalse(settings.isOn("audio.silencePhone"))
        assertEquals(listOf("""{"values":{"audio.silencePhone":false},"t":"settings"}"""), sent)
        receive("""{"t":"setSetting","id":"clipboard.sync","value":false}""")
        receive("""{"t":"setSetting","id":"audio.silencePhone","value":"off"}""")
        assertEquals(1, sent.size)
        assertTrue(settings.isOn("clipboard.sync"))
    }

    @Test
    fun changingAPcSettingAsksThePcAndChangesNothingLocally() {
        assertTrue(settings.change("screen.fps", JsonPrimitive(60)))
        assertEquals(listOf("""{"id":"screen.fps","value":60,"t":"setSetting"}"""), sent)
        assertEquals(JsonPrimitive("auto"), settings.value("screen.fps"))
        assertFalse(settings.change("screen.fps", JsonPrimitive(61)))
        assertEquals(1, sent.size)
    }

    @Test
    fun storedValuesSurviveARestart() {
        settings.change("audio.silencePhone", JsonPrimitive(false))
        val again = SharedSettings({ stored[it] }, { _, _ -> }, { true }).apply { declare(listOf(toggle("audio.silencePhone", "x", Owner.Phone, true))) }
        assertFalse(again.isOn("audio.silencePhone"))
    }

    @Test
    fun pcOwnedRelaySettingsAreRememberedAndRejectOtherJsonTypes() {
        val declarations = listOf(
            SharedSetting("link.relayUrl", "Relay address", Owner.Pc, JsonPrimitive("")),
            toggle("link.away", "Away mode", Owner.Pc, false),
        )
        settings.declare(declarations)
        assertFalse(settings.isOn("link.away"))
        assertEquals(JsonPrimitive(""), settings.value("link.relayUrl"))
        receive("""{"t":"settings","values":{"link.away":true,"link.relayUrl":"wss://relay.example"}}""")
        receive("""{"t":"settings","values":{"link.away":"false","link.relayUrl":false}}""")
        val restored = SharedSettings({ stored[it] }, { _, _ -> }, { true }).apply { declare(declarations) }
        assertTrue(restored.isOn("link.away"))
        assertEquals(JsonPrimitive("wss://relay.example"), restored.value("link.relayUrl"))
    }
}
