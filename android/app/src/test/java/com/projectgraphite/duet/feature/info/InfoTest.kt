package com.projectgraphite.duet.feature.info

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Test

class InfoTest {
    @Test
    fun pcStatusShowsTwoHomeLines() {
        val status = parseMessage(
            """{"t":"pcStatus","locked":false,"idleSeconds":42,"cpu":17,"memoryUsed":9123456789,"memoryTotal":34359738368,"diskFree":120034123776,"diskTotal":511101108224,"network":"ethernet"}""",
        )!!.second.decode<PcStatus>()
        assertEquals(listOf("Unlocked · active now", "CPU 17% · Memory 27% · 112 GB free"), status.homeLines())
        assertEquals(listOf("Unlocked · idle 12 min", "CPU 17% · Memory 27% · 112 GB free"), status.copy(idleSeconds = 725).homeLines())
        assertEquals(
            listOf("Locked · idle 2 h", "Battery 80% · CPU 17% · Memory 27% · 112 GB free"),
            status.copy(locked = true, idleSeconds = 7500, battery = PcBattery(80, true)).homeLines(),
        )
    }

    @Test
    fun pcDetailsBecomeShortLabelledRows() {
        val rows = pcRows(parseMessage("""{"t":"pcInfo","name":"Scratch PC","windows":"Windows 11 24H2","battery":{"level":80,"charging":true},"uptimeSeconds":11100,"app":"1.3.0","note":"ignored"}""")!!.second)
        assertEquals(
            listOf("Name" to "Scratch PC", "Windows" to "Windows 11 24H2", "Battery" to "80%, charging", "Up for" to "3 h 5 min", "Duet" to "1.3.0"),
            rows,
        )
        assertEquals(listOf("Name" to "x".repeat(120)), pcRows(parseMessage("""{"t":"pcInfo","name":"${"x".repeat(500)}"}""")!!.second))
    }

    @Test
    fun phoneInfoKeepsItsWireShape() {
        assertEquals(
            """{"android":"16","securityPatch":"2026-11-05","model":"Google Pixel","battery":{"level":80,"charging":false,"temperature":30.5,"health":"good"},""" +
                """"storage":{"free":1,"total":2},"memory":{"free":3,"total":4},"display":{"width":1080,"height":2400,"refresh":120},""" +
                """"network":{"type":"wifi","address":"192.168.1.5","linkMbps":866},"uptimeSeconds":60,"app":"1.3.0","t":"phoneInfo"}""",
            DuetJson.encodeToString(
                PhoneInfo(
                    "16", "2026-11-05", "Google Pixel", PhoneBattery(80, false, 30.5, "good"), Space(1, 2), Space(3, 4),
                    PhoneDisplay(1080, 2400, 120), PhoneNetwork("wifi", "192.168.1.5", 866), 60, "1.3.0",
                ),
            ),
        )
    }
}
