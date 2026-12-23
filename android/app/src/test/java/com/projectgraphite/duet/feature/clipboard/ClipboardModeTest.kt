package com.projectgraphite.duet.feature.clipboard

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ClipboardMode
import com.projectgraphite.duet.core.SharedSettings
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import com.projectgraphite.duet.core.replacing
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ClipboardModeTest {
    private fun settings(stored: Map<String, String>) = SharedSettings({ stored[it] }, { _, _ -> }, { true }).apply {
        val choices = ClipboardMode.entries.map { choice(it.value, it.name) }
        declare(listOf(pick("clipboard.mode", "Clipboard sync", choices[ClipboardMode.Both.ordinal], *choices.toTypedArray()).replacing("clipboard.sync", ClipboardMode::fromSync)))
    }

    @Test
    fun automaticClipsFollowTheModeAndManualOnesAlwaysGo() {
        assertEquals(listOf(false, true, false, true), ClipboardMode.entries.map { it.takesFromPc(false) })
        assertEquals(listOf(false, false, true, true), ClipboardMode.entries.map { it.sendsToPc(false) })
        assertTrue(ClipboardMode.entries.all { it.takesFromPc(true) && it.sendsToPc(true) })
    }

    @Test
    fun bankingSafeKeepsExplicitSendsInEveryMode() {
        assertTrue(ClipboardMode.entries.none { it.sendsToPc(manual = false, bankingSafe = true) })
        assertTrue(ClipboardMode.entries.all { it.sendsToPc(manual = true, bankingSafe = true) })
    }

    @Test
    fun theShownModeSaysWhenPhoneToPcIsManual() {
        assertEquals(ClipboardMode.entries.map { it.label }, ClipboardMode.entries.map { it.effectiveLabel(bankingSafe = false) })
        assertEquals(
            listOf(R.string.clipboard_mode_off, R.string.clipboard_mode_pc_to_phone, R.string.clipboard_mode_phone_to_pc_manual, R.string.clipboard_mode_both_manual),
            ClipboardMode.entries.map { it.effectiveLabel(bankingSafe = true) },
        )
    }

    @Test
    fun valuesReadBackAndUnknownOnesMeanBothWays() {
        assertEquals(ClipboardMode.PcToPhone, ClipboardMode.of(JsonPrimitive("pcToPhone")))
        assertEquals(ClipboardMode.Off, ClipboardMode.of(JsonPrimitive("off")))
        assertEquals(ClipboardMode.Both, ClipboardMode.of(JsonPrimitive("sideways")))
        assertEquals(ClipboardMode.Both, ClipboardMode.of(JsonPrimitive(true)))
    }

    @Test
    fun aStoredSyncSwitchBecomesAMode() {
        assertEquals(JsonPrimitive("both"), settings(mapOf("clipboard.sync" to "true")).value("clipboard.mode"))
        assertEquals(JsonPrimitive("off"), settings(mapOf("clipboard.sync" to "false")).value("clipboard.mode"))
        assertEquals(JsonPrimitive("phoneToPc"), settings(mapOf("clipboard.sync" to "false", "clipboard.mode" to "\"phoneToPc\"")).value("clipboard.mode"))
        assertEquals(JsonPrimitive("both"), settings(emptyMap()).value("clipboard.mode"))
        assertEquals(JsonPrimitive("both"), settings(mapOf("clipboard.sync" to "\"maybe\"")).value("clipboard.mode"))
    }

    @Test
    fun onlyManualClipsCarryTheMark() {
        assertEquals("""{"text":"hi","manual":true,"t":"clipboard"}""", DuetJson.encodeToString(Clipboard("hi", true)))
        assertEquals("""{"text":"hi","t":"clipboard"}""", DuetJson.encodeToString(Clipboard("hi")))
        assertFalse(parseMessage("""{"t":"clipboard","text":"hi"}""")!!.second.decode<Clipboard>().manual)
        assertTrue(parseMessage("""{"t":"clipboard","text":"hi","manual":true}""")!!.second.decode<Clipboard>().manual)
    }

    @Test
    fun privateTextAndPicturesCarryTheFlag() {
        assertEquals("""{"text":"hi","private":true,"t":"clipboard"}""", DuetJson.encodeToString(Clipboard("hi", isPrivate = true)))
        assertEquals("""{"png":"AAAA","manual":true,"private":true,"t":"clipboardImage"}""", DuetJson.encodeToString(ClipboardImage("AAAA", manual = true, isPrivate = true)))
        assertEquals("""{"png":"AAAA","t":"clipboardImage"}""", DuetJson.encodeToString(ClipboardImage("AAAA")))
        assertFalse(parseMessage("""{"t":"clipboard","text":"hi"}""")!!.second.decode<Clipboard>().isPrivate)
        assertFalse(parseMessage("""{"t":"clipboardImage","png":"AAAA"}""")!!.second.decode<ClipboardImage>().isPrivate)
        assertTrue(parseMessage("""{"t":"clipboard","text":"hi","private":true}""")!!.second.decode<Clipboard>().isPrivate)
        assertTrue(parseMessage("""{"t":"clipboardImage","png":"AAAA","private":true}""")!!.second.decode<ClipboardImage>().isPrivate)
    }
}
