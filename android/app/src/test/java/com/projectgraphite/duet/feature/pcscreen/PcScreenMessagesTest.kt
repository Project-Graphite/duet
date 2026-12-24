package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenMessagesTest {
    @Test
    fun elevatedDefaultsOffAndSasHasOnlyItsType() {
        val (_, normal) = requireNotNull(parseMessage("""{"t":"pcScreenState","enabled":true,"state":"idle"}"""))
        val (_, elevated) = requireNotNull(parseMessage("""{"t":"pcScreenState","enabled":true,"state":"on","elevated":true}"""))
        assertEquals(false, normal.decode<PcScreenState>().elevated)
        assertTrue(elevated.decode<PcScreenState>().elevated)
        val (type, sas) = requireNotNull(parseMessage(DuetJson.encodeToString(PcSas())))
        assertEquals("sas", type)
        assertEquals(setOf("t"), sas.keys)
    }

    @Test
    fun picturesOfTheDisplaysDefaultOff() {
        val (_, normal) = requireNotNull(parseMessage("""{"t":"pcScreenState","enabled":true,"state":"idle"}"""))
        val (_, pictured) = requireNotNull(parseMessage("""{"t":"pcScreenState","enabled":true,"state":"idle","pictures":true}"""))
        assertEquals(false, normal.decode<PcScreenState>().pictures)
        assertTrue(pictured.decode<PcScreenState>().pictures)
        assertEquals("""{"t":"pcScreenLook"}""", DuetJson.encodeToString(PcScreenLook()))
        val (type, picture) = requireNotNull(parseMessage("""{"t":"pcScreenPicture","monitor":"1","data":"AQID"}"""))
        assertEquals("pcScreenPicture", type)
        assertEquals(PcScreenPicture("1", "AQID"), picture.decode<PcScreenPicture>())
    }

    @Test
    fun startAndStopHaveTheSpecifiedFields() {
        val (startType, start) = requireNotNull(parseMessage(DuetJson.encodeToString(PcScreenStart(7, "1", 1920, 60))))
        val (stopType, stop) = requireNotNull(parseMessage(DuetJson.encodeToString(PcScreenStop(7))))
        assertEquals("pcScreenRequest", startType)
        assertEquals(startType, stopType)
        assertEquals(setOf("t", "request", "on", "monitor", "monitors", "maxSize", "maxFps"), start.keys)
        assertEquals(listOf("1"), start.decode<PcScreenStart>().monitors)
        assertEquals(listOf("2", "1"), PcScreenStart(8, "2", 1920, 60, listOf("2", "1")).monitors)
        assertEquals(setOf("t", "request", "on"), stop.keys)
        assertTrue(start.decode<PcScreenStart>().on)
        assertEquals(false, stop.decode<PcScreenStop>().on)
    }

    @Test
    fun decodesAnAdvertisedDisplayAndATerminalRouteReason() {
        val (_, advertised) = requireNotNull(parseMessage(
            """{"t":"pcScreenState","enabled":true,"state":"idle","monitors":[{"id":"1","name":"Display 1","width":2560,"height":1440,"primary":true}]}""",
        ))
        assertEquals(PcMonitor("1", "Display 1", 2560, 1440, true), advertised.decode<PcScreenState>().monitors.single())
        val (_, together) = requireNotNull(parseMessage(
            """{"t":"pcScreenState","enabled":true,"state":"idle","multi":true,"monitors":[{"id":"2","name":"Display 2","width":1440,"height":2560,"primary":false,"x":-1440,"y":0}]}""",
        ))
        assertTrue(together.decode<PcScreenState>().multi)
        assertEquals(PcMonitor("2", "Display 2", 1440, 2560, false, -1440, 0), together.decode<PcScreenState>().monitors.single())
        assertEquals(listOf("1"), PcScreenOpen(7, "1", "h264", 1280, 720, 60, 4_000_000).shown)
        assertEquals(listOf("1", "2"), PcScreenOpen(7, "1", "h264", 1280, 720, 60, 4_000_000, listOf("1", "2")).shown)
        val (_, terminal) = requireNotNull(parseMessage(
            """{"t":"pcScreenState","enabled":true,"state":"idle","request":7,"error":"needs-stream-route"}""",
        ))
        assertEquals(7L, terminal.decode<PcScreenState>().request)
        assertEquals("needs-stream-route", terminal.decode<PcScreenState>().error)
    }

    @Test
    fun decodesStraightAlphaBgraAndTheHotspot() {
        val bytes = byteArrayOf(0, 2, 0, 1, 0, 1, 0, 0, 0x76, 0x54, 0x32, 0x10, 3, 2, 1, -1)
        val shape = requireNotNull(PcCursorShape.parse(bytes))
        assertEquals(2, shape.width)
        assertEquals(1, shape.height)
        assertEquals(1, shape.hotX)
        assertEquals(0, shape.hotY)
        assertArrayEquals(intArrayOf(0x10325476, 0xff010203.toInt()), shape.argb)
    }

    @Test
    fun sendsCursorModeAndFractionalDetents() {
        val (mode, cursor) = requireNotNull(parseMessage(DuetJson.encodeToString(PcCursorMode(false))))
        assertEquals("cursor", mode)
        assertEquals(false, cursor.decode<PcCursorMode>().local)
        val (scroll, wheel) = requireNotNull(parseMessage(DuetJson.encodeToString(PcScroll(0.5f, 0.5f, 0.25f, -0.5f))))
        assertEquals("scroll", scroll)
        assertEquals(0.25f, wheel.decode<PcScroll>().dx, 0f)
        assertEquals(-0.5f, wheel.decode<PcScroll>().dy, 0f)
    }

    @Test
    fun boundsCursorDimensionsHotspotAndExactPayloadLength() {
        assertNull(PcCursorShape.parse(ByteArray(7)))
        val pixel = byteArrayOf(0, 1, 0, 1, 0, 0, 0, 0, 1, 2, 3, 4)
        assertNull(PcCursorShape.parse(pixel.copyOf(11)))
        assertNull(PcCursorShape.parse(pixel.copyOf(13)))
        assertNull(PcCursorShape.parse(pixel.clone().apply { this[5] = 1 }))
        assertNull(PcCursorShape.parse(pixel.clone().apply { this[7] = 1 }))
        assertNull(PcCursorShape.parse(pixel.clone().apply { this[1] = 0 }))
        val maximum = ByteArray(8 + 128 * 128 * 4).apply { this[1] = -128; this[3] = -128 }
        assertEquals(128 * 128, requireNotNull(PcCursorShape.parse(maximum)).argb.size)
        assertNull(PcCursorShape.parse(maximum.clone().apply { this[1] = -127 }))
        assertNull(PcCursorShape.parse(maximum.clone().apply { this[3] = -127 }))
    }

    @Test
    fun aPcKnownToBeOlderThanTwoPointFiveIsTooOldForPcScreen() {
        assertTrue(pcTooOldForScreen("2.4.9"))
        assertTrue(pcTooOldForScreen("1.9.0"))
    }

    @Test
    fun aPcOfTwoPointFiveOrNewerOrOfUnknownVersionIsNotTooOldForPcScreen() {
        assertFalse(pcTooOldForScreen("2.5.0"))
        assertFalse(pcTooOldForScreen("2.7.1"))
        assertFalse(pcTooOldForScreen("3.0.0"))
        assertFalse(pcTooOldForScreen("0.0.0"))
        assertFalse(pcTooOldForScreen(null))
        assertFalse(pcTooOldForScreen("dev"))
    }
}
