package com.projectgraphite.duet.core

import com.projectgraphite.duet.core.protocol.parseMessage
import com.projectgraphite.duet.feature.control.BANKING_SAFE
import com.projectgraphite.duet.feature.control.bankingSafeSetting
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
    fun onlySettingsTheCurrentPcSentAreAdvertisedAndANewSessionForgetsThem() {
        assertTrue(settings.advertised.value.isEmpty())
        receive("""{"t":"settings","values":{"screen.fps":120,"unknown":1}}""")
        assertTrue("screen.fps" in settings.advertised.value)
        assertFalse("clipboard.sync" in settings.advertised.value)
        settings.newSession()
        assertTrue(settings.advertised.value.isEmpty())
    }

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
    fun playbackVolumeAcceptsOnlyUnquotedIntegersInRange() {
        val id = "audio.playbackVolume"
        settings.declare(listOf(SharedSetting(id, "Wi-Fi playback volume", Owner.Pc, JsonPrimitive(100), range = 0..100)))
        assertTrue(settings.change(id, JsonPrimitive(0)))
        assertFalse(settings.change(id, JsonPrimitive(101)))
        assertFalse(settings.change(id, JsonPrimitive("50")))
        assertFalse(settings.change(id, JsonPrimitive(50.5)))
        receive("""{"t":"settings","values":{"audio.playbackVolume":45}}""")
        assertEquals(JsonPrimitive(45), settings.value(id))
        receive("""{"t":"settings","values":{"audio.playbackVolume":-1}}""")
        assertEquals(JsonPrimitive(45), settings.value(id))
    }

    @Test
    fun storedValuesSurviveARestart() {
        settings.change("audio.silencePhone", JsonPrimitive(false))
        val again = SharedSettings({ stored[it] }, { _, _ -> }, { true }).apply { declare(listOf(toggle("audio.silencePhone", "x", Owner.Phone, true))) }
        assertFalse(again.isOn("audio.silencePhone"))
    }

    @Test
    fun thePhoneAloneCanChangeBankingSafeAndReportsItToThePc() {
        settings.declare(listOf(bankingSafeSetting("Safe for banking apps")))
        assertTrue(settings.isOn(BANKING_SAFE))
        receive("""{"t":"setSetting","id":"phone.bankingSafe","value":false}""")
        receive("""{"t":"settings","values":{"phone.bankingSafe":false}}""")
        assertTrue(settings.isOn(BANKING_SAFE))
        assertFalse(stored.containsKey(BANKING_SAFE))
        assertTrue(sent.isEmpty())

        assertTrue(settings.change(BANKING_SAFE, JsonPrimitive(false)))
        assertFalse(settings.isOn(BANKING_SAFE))
        assertEquals("false", stored[BANKING_SAFE])
        assertEquals("""{"values":{"audio.silencePhone":true,"phone.bankingSafe":false},"t":"settings"}""", sent.single())
        receive("""{"t":"setSetting","id":"phone.bankingSafe","value":true}""")
        assertFalse(settings.isOn(BANKING_SAFE))
        assertEquals(1, sent.size)
    }

    @Test
    fun pcOwnedAwayToggleIsRememberedAndRejectsOtherJsonTypes() {
        val declarations = listOf(toggle("link.away", "Away mode", Owner.Pc, false))
        settings.declare(declarations)
        assertFalse(settings.isOn("link.away"))
        receive("""{"t":"settings","values":{"link.away":true}}""")
        receive("""{"t":"settings","values":{"link.away":"false"}}""")
        val restored = SharedSettings({ stored[it] }, { _, _ -> }, { true }).apply { declare(declarations) }
        assertTrue(restored.isOn("link.away"))
    }
}
