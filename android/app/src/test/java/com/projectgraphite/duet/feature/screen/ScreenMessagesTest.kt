package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.protocol.BitrateControl
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import com.projectgraphite.duet.feature.audio.AudioReady
import com.projectgraphite.duet.feature.grants.Grants
import kotlinx.serialization.SerializationException
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Test

class ScreenMessagesTest {
    @Test
    fun screenFirstLineDecodesWithControlOptional() {
        val (_, body) = parseMessage("""{"t":"screen","pcId":"7f3c","token":"AAAA","maxSize":1920,"fps":60,"bitrate":8000000,"control":true}""")!!
        assertEquals(ScreenStreamRequest(1920, 60, 8_000_000, true), body.decode<ScreenStreamRequest>())
        val (_, plain) = parseMessage("""{"t":"screen","pcId":"7f3c","token":"AAAA","maxSize":1280,"fps":30,"bitrate":4000000}""")!!
        assertFalse(plain.decode<ScreenStreamRequest>().control)
    }

    @Test
    fun readyLinesKeepTheirWireShape() {
        assertEquals(
            """{"codec":"h264","width":886,"height":1920,"fps":120,"control":true,"displayRefresh":120,"t":"streamReady"}""",
            DuetJson.encodeToString(ScreenReady("h264", 886, 1920, 120, true, 120)),
        )
        assertEquals("""{"codec":"pcm","sampleRate":48000,"channels":2,"t":"streamReady"}""", DuetJson.encodeToString(AudioReady("pcm", 48000, 2)))
    }

    @Test
    fun controlLinesDecode() {
        assertEquals(PointerLine("move", 0.5f, 0.25f), parseMessage("""{"t":"pointer","action":"move","x":0.5,"y":0.25}""")!!.second.decode<PointerLine>())
        assertEquals(ScrollLine(0.5f, 0.5f, 0f, -1f), parseMessage("""{"t":"scroll","x":0.5,"y":0.5,"dx":0,"dy":-1}""")!!.second.decode<ScrollLine>())
        assertEquals(KeyLine("backspace"), parseMessage("""{"t":"key","key":"backspace"}""")!!.second.decode<KeyLine>())
        assertEquals(TextLine("abc"), parseMessage("""{"t":"text","value":"abc"}""")!!.second.decode<TextLine>())
    }

    @Test
    fun outOfRangeNumbersAreMalformed() {
        listOf(
            """{"maxSize":1920,"fps":0,"bitrate":8000000}""",
            """{"maxSize":1920,"fps":60,"bitrate":2147483647}""",
            """{"maxSize":0,"fps":60,"bitrate":8000000}""",
        ).forEach { assertThrows(it, SerializationException::class.java) { DuetJson.decodeFromString<ScreenStreamRequest>(it) } }
        assertThrows(SerializationException::class.java) { parseMessage("""{"t":"bitrate","value":-1}""")!!.second.decode<BitrateControl>() }
        assertEquals(BitrateControl(4_000_000), parseMessage("""{"t":"bitrate","value":4000000}""")!!.second.decode<BitrateControl>())
    }

    @Test
    fun controlLinesOutOfBoundsAreMalformed() {
        listOf(
            """{"t":"pointer","action":"tap","x":0.5,"y":0.5}""",
            """{"t":"pointer","action":"move","x":1.5,"y":0.5}""",
        ).forEach { assertThrows(it, SerializationException::class.java) { parseMessage(it)!!.second.decode<PointerLine>() } }
        assertThrows(SerializationException::class.java) { PointerLine("move", Float.NaN, 0.5f) }
        assertThrows(SerializationException::class.java) { ScrollLine(0.5f, 0.5f, 0f, Float.POSITIVE_INFINITY) }
        assertThrows(SerializationException::class.java) { KeyLine("k".repeat(MAX_KEY_CHARS + 1)) }
        assertThrows(SerializationException::class.java) { TextLine("a".repeat(MAX_TEXT_CHARS + 1)) }
        assertEquals(MAX_TEXT_CHARS, TextLine("a".repeat(MAX_TEXT_CHARS)).value.length)
    }

    @Test
    fun grantsKeepTheirWireShape() {
        assertEquals(
            """{"projectMedia":true,"overlay":true,"secureSettings":true,"accessibility":false,"legacyWireless":false,"installUpdates":true,"dndAccess":false,"allFiles":true,"t":"grants"}""",
            DuetJson.encodeToString(Grants(projectMedia = true, overlay = true, secureSettings = true, accessibility = false, legacyWireless = false, installUpdates = true, dndAccess = false, allFiles = true)),
        )
    }
}
