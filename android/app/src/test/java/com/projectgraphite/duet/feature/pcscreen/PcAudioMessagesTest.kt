package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.serialization.SerializationException
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class PcAudioMessagesTest {
    @Test
    fun requestStartAndStopCarryTheExpectedWireFields() {
        val (startType, start) = requireNotNull(parseMessage(DuetJson.encodeToString(PcAudioRequest(3, true))))
        val (stopType, stop) = requireNotNull(parseMessage(DuetJson.encodeToString(PcAudioRequest(3, false))))
        assertEquals("pcAudioRequest", startType)
        assertEquals("pcAudioRequest", stopType)
        assertEquals(setOf("t", "request", "on"), start.keys)
        assertEquals(setOf("t", "request", "on"), stop.keys)
        assertEquals(3L, start.decode<PcAudioRequest>().request)
        assertTrue(start.decode<PcAudioRequest>().on)
        assertFalse(stop.decode<PcAudioRequest>().on)
    }

    @Test
    fun decodesPcAudioStateWithAndWithoutOptionalFields() {
        val (_, full) = requireNotNull(parseMessage(
            """{"t":"pcAudioState","enabled":true,"state":"idle","request":3,"error":"capture-lost"}""",
        ))
        val decodedFull = full.decode<PcAudioState>()
        assertTrue(decodedFull.enabled)
        assertEquals("idle", decodedFull.state)
        assertEquals(3L, decodedFull.request)
        assertEquals("capture-lost", decodedFull.error)

        val (_, minimal) = requireNotNull(parseMessage("""{"t":"pcAudioState","state":"on","request":4}"""))
        val decodedMinimal = minimal.decode<PcAudioState>()
        assertTrue(decodedMinimal.enabled)
        assertEquals("on", decodedMinimal.state)
        assertEquals(4L, decodedMinimal.request)
        assertNull(decodedMinimal.error)
    }

    @Test
    fun decodesWifiPcmAndAwayAacOpeningLines() {
        val (_, wifi) = requireNotNull(parseMessage(
            """{"t":"pcAudio","pcId":"pc1","token":"tok","request":3,"codec":"pcm","sampleRate":48000,"channels":2}""",
        ))
        val pcm = wifi.decode<PcAudioOpen>()
        assertEquals(3L, pcm.request)
        assertEquals("pcm", pcm.codec)
        assertEquals(48_000, pcm.sampleRate)
        assertEquals(2, pcm.channels)
        assertNull(pcm.bitrate)

        val (_, away) = requireNotNull(parseMessage(
            """{"t":"pcAudio","pcId":"pc1","token":"tok","request":4,"codec":"aac","sampleRate":48000,"channels":2,"bitrate":96000}""",
        ))
        val aac = away.decode<PcAudioOpen>()
        assertEquals(4L, aac.request)
        assertEquals("aac", aac.codec)
        assertEquals(48_000, aac.sampleRate)
        assertEquals(2, aac.channels)
        assertEquals(96_000, aac.bitrate)
    }

    @Test
    fun rejectsOutOfRangeAudioFormats() {
        val badLines = listOf(
            """{"t":"pcAudio","request":1,"codec":"opus","sampleRate":48000,"channels":2}""",
            """{"t":"pcAudio","request":1,"codec":"pcm","sampleRate":44100,"channels":2}""",
            """{"t":"pcAudio","request":1,"codec":"pcm","sampleRate":48000,"channels":1}""",
            """{"t":"pcAudio","request":1,"codec":"pcm","sampleRate":48000,"channels":2,"bitrate":96000}""",
            """{"t":"pcAudio","request":1,"codec":"aac","sampleRate":48000,"channels":2,"bitrate":8000}""",
            """{"t":"pcAudio","request":1,"codec":"aac","sampleRate":48000,"channels":2,"bitrate":999000}""",
        )
        for (line in badLines) {
            val (_, body) = requireNotNull(parseMessage(line))
            assertThrows(line, SerializationException::class.java) { body.decode<PcAudioOpen>() }
        }
    }

    @Test
    fun busyReasonUsesTheEchoMessage() {
        assertEquals(UiText(R.string.pcscreen_audio_echo), PC_AUDIO_ECHO_NOTE)
        assertEquals(PC_AUDIO_ECHO_NOTE, pcAudioReason("busy"))
    }
}
