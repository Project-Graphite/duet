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
        assertNull(pcTextKey("ok"))
        assertNull(pcTextKey("🙂"))
    }
}
