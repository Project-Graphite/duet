package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.MAX_LINE_BYTES
import com.projectgraphite.duet.feature.clipboard.Clipboard
import com.projectgraphite.duet.feature.files.Downloads
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException

class LineIoTest {
    @Test
    fun lineOfExactlyTheLimitIsRead() {
        val input = ByteArrayInputStream(ByteArray(MAX_LINE_BYTES) { 'a'.code.toByte() } + '\n'.code.toByte())
        assertEquals(MAX_LINE_BYTES, input.readLineUtf8()!!.length)
        assertNull(input.readLineUtf8())
    }

    @Test
    fun lineOverTheLimitThrows() {
        val input = ByteArrayInputStream(ByteArray(MAX_LINE_BYTES + 1) { 'a'.code.toByte() } + '\n'.code.toByte())
        assertThrows(IOException::class.java) { input.readLineUtf8() }
    }

    @Test
    fun partialLineAtEndOfStreamIsReturned() {
        val input = ByteArrayInputStream("{\"t\":\"ping\"}\n{\"t\":\"po".toByteArray(Charsets.UTF_8))
        assertEquals("{\"t\":\"ping\"}", input.readLineUtf8())
        assertEquals("{\"t\":\"po", input.readLineUtf8())
        assertNull(input.readLineUtf8())
    }

    @Test
    fun multiByteCharactersSurvive() {
        val input = ByteArrayInputStream("Café ✓ 😀\nnext".toByteArray(Charsets.UTF_8))
        assertEquals("Café ✓ 😀", input.readLineUtf8())
        assertEquals("next", input.readLineUtf8())
    }

    @Test
    fun emptyInputReadsAsEnd() {
        assertNull(ByteArrayInputStream(ByteArray(0)).readLineUtf8())
    }

    @Test
    fun clipboardLinesStopShortOfTheLimit() {
        val envelope = DuetJson.encodeToString(Clipboard("")).length
        assertTrue(fitsOnOneLine(DuetJson.encodeToString(Clipboard("a".repeat(MAX_LINE_BYTES - envelope - 1)))))
        assertFalse(fitsOnOneLine(DuetJson.encodeToString(Clipboard("a".repeat(MAX_LINE_BYTES - envelope)))))
        assertFalse(fitsOnOneLine(DuetJson.encodeToString(Clipboard("é".repeat(MAX_LINE_BYTES / 2)))))
    }

    @Test
    fun copyExactlyStopsAtTheSize() {
        val output = ByteArrayOutputStream()
        Downloads.copyExactly(ByteArrayInputStream(ByteArray(10) { it.toByte() }), output, 4)
        assertArrayEquals(byteArrayOf(0, 1, 2, 3), output.toByteArray())
    }

    @Test
    fun copyExactlyThrowsWhenTheInputEndsEarly() {
        assertThrows(IOException::class.java) { Downloads.copyExactly(ByteArrayInputStream(ByteArray(3)), ByteArrayOutputStream(), 4) }
    }
}
