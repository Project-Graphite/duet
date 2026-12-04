package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenKeyboardTest {
    @Test
    fun commitsUnicodeWithinTheWireLimitAndKeepsSupplementaryCharactersWhole() {
        val sent = mutableListOf<Pair<String, String>>()
        val long = "x".repeat(255)
        pcTextInput(long + "🙂é\r\n中\t!\u0000", { sent += "text" to it }, { sent += "key" to it })
        assertEquals(listOf("text" to long, "text" to "🙂é", "key" to "enter", "text" to "中", "key" to "tab", "text" to "!"), sent)
    }

    @Test
    fun recognizesSingleImeCharactersForArmedModifierChords() {
        assertEquals("c", pcTextKey("C"))
        assertEquals("space", pcTextKey(" "))
        assertEquals("1", pcTextKey("1"))
        assertEquals("minus", pcTextKey("-"))
        assertEquals("backslash", pcTextKey("\\"))
        assertEquals("apostrophe", pcTextKey("'"))
        assertEquals("grave", pcTextKey("`"))
        assertNull(pcTextKey("ok"))
        assertNull(pcTextKey("🙂"))
    }

    @Test
    fun modifiersArmForOneKeyLockOnSecondTapAndClearOnThirdTap() {
        val modifiers = PcModifiers()
        for (name in listOf("ctrl", "alt", "shift", "win")) {
            modifiers.tap(name)
            assertEquals(PcModifierState.Armed, modifiers.states[name])
            assertEquals(listOf(name), modifiers.take())
            assertEquals(emptyMap<String, PcModifierState>(), modifiers.states)
            modifiers.tap(name)
            modifiers.tap(name)
            assertEquals(PcModifierState.Locked, modifiers.states[name])
            assertEquals(listOf(name), modifiers.take())
            assertEquals(listOf(name), modifiers.take())
            modifiers.tap(name)
            assertEquals(emptyList<String>(), modifiers.take())
        }
    }

    @Test
    fun composingTextReachesThePcAsItChangesAndCorrectionsBackspaceOnlyWhatDiffers() {
        val sent = mutableListOf<Pair<String, String>>()
        val text = { value: String -> sent += "text" to value }
        val key = { name: String -> sent += "key" to name }
        pcTextChange("", "te", text, key)
        pcTextChange("te", "teh", text, key)
        pcTextChange("teh", "the ", text, key)
        pcTextChange("the ", "the ", text, key)
        pcTextChange("a🙂", "a", text, key)
        assertEquals(listOf("text" to "te", "text" to "h", "key" to "backspace", "key" to "backspace", "text" to "he ", "key" to "backspace"), sent)
    }

    @Test
    fun fullKeyboardIsASeventyFivePercentLayoutOfEqualRows() {
        assertEquals(6, PC_KEYBOARD.size)
        PC_KEYBOARD.forEach { assertEquals(16f, it.sumOf { key -> key.width.toDouble() }.toFloat(), 0.001f) }
        val names = PC_KEYBOARD.flatten().map { it.name }.toSet()
        assertTrue(names.containsAll(listOf("escape", "f12", "delete", "backspace", "home", "pageup", "pagedown", "end", "capslock", "enter", "up", "left", "down", "right", "menu", "grave", "backslash")))
        assertTrue(names.containsAll(PC_MODIFIER_KEYS))
        assertTrue(names.containsAll(('a'..'z').map { it.toString() } + ('0'..'9').map { it.toString() }))
    }

    @Test
    fun keysShowAndTypeTheirShiftedAndCapsLockCharacters() {
        val keys = PC_KEYBOARD.flatten().associateBy { it.name }
        val a = keys.getValue("a")
        val one = keys.getValue("1")
        assertEquals("a", pcKeyText(a, false, false))
        assertEquals("A", pcKeyText(a, true, false))
        assertEquals("A", pcKeyText(a, false, true))
        assertEquals("a", pcKeyText(a, true, true))
        assertEquals("1", pcKeyText(one, false, true))
        assertEquals("!", pcKeyText(one, true, false))
        assertEquals(" ", pcKeyText(keys.getValue("space"), true, false))
        assertNull(pcKeyText(keys.getValue("f5"), false, false))
        assertEquals("Tab", pcKeyLabel(keys.getValue("tab"), true, true))
        assertEquals("|", pcKeyLabel(keys.getValue("backslash"), true, false))
    }

    @Test
    fun previewFollowsTypingBackspaceAndEnterAndKeepsTheLatestText() {
        var shown = pcPreview("", "hi🙂")
        shown = pcPreviewKey(shown, "backspace")
        shown = pcPreviewKey(shown, "enter")
        shown = pcPreviewKey(shown, "left")
        assertEquals("hi↵", shown)
        assertEquals(160, pcPreview("", "x".repeat(200)).length)
        assertEquals(PcTyping.Compose, pcTyping(preview = true, compose = true))
        assertEquals(PcTyping.Preview, pcTyping(preview = true, compose = false))
        assertEquals(PcTyping.Live, pcTyping(preview = false, compose = false))
    }

    @Test
    fun consumingAChordKeepsLockedModifiersAndReleasesArmedOnes() {
        val modifiers = PcModifiers()
        modifiers.tap("ctrl")
        modifiers.tap("ctrl")
        modifiers.tap("alt")
        assertEquals(listOf("ctrl", "alt"), modifiers.take())
        assertEquals(mapOf("ctrl" to PcModifierState.Locked), modifiers.states)
        modifiers.reset()
        assertEquals(emptyList<String>(), modifiers.take())
    }
}
