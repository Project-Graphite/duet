package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenMessagesTest {
    @Test
    fun startAndStopHaveTheSpecifiedFields() {
        val (startType, start) = requireNotNull(parseMessage(DuetJson.encodeToString(PcScreenStart(7, "1", 1920, 60))))
        val (stopType, stop) = requireNotNull(parseMessage(DuetJson.encodeToString(PcScreenStop(7))))
        assertEquals("pcScreenRequest", startType)
        assertEquals(startType, stopType)
        assertEquals(setOf("t", "request", "on", "monitor", "maxSize", "maxFps"), start.keys)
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
        val (_, terminal) = requireNotNull(parseMessage(
            """{"t":"pcScreenState","enabled":true,"state":"idle","request":7,"error":"needs-stream-route"}""",
        ))
        assertEquals(7L, terminal.decode<PcScreenState>().request)
        assertEquals("needs-stream-route", terminal.decode<PcScreenState>().error)
    }
}
