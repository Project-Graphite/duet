package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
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
