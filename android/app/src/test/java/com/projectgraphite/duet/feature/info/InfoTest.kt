package com.projectgraphite.duet.feature.info

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.serialization.SerializationException
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test

class InfoTest {
    @Test
    fun pcStatusRejectsValuesOutOfRange() {
        val good = """{"t":"pcStatus","locked":false,"idleSeconds":42,"cpu":17,"memoryUsed":9,"memoryTotal":10,"diskFree":5,"diskTotal":10,"battery":{"level":80,"charging":true},"network":"wifi"}"""
        parseMessage(good)!!.second.decode<PcStatus>()
        listOf(
            "\"idleSeconds\":42" to "\"idleSeconds\":-1",
            "\"idleSeconds\":42" to "\"idleSeconds\":106751991167300",
            "\"cpu\":17" to "\"cpu\":-10",
            "\"cpu\":17" to "\"cpu\":101",
            "\"memoryUsed\":9" to "\"memoryUsed\":11",
            "\"memoryTotal\":10" to "\"memoryTotal\":-10",
            "\"diskFree\":5" to "\"diskFree\":11",
            "\"diskTotal\":10" to "\"diskTotal\":-1",
            "\"level\":80" to "\"level\":-50",
            "\"level\":80" to "\"level\":900",
        ).forEach { (from, to) ->
            assertThrows(SerializationException::class.java) { parseMessage(good.replace(from, to))!!.second.decode<PcStatus>() }
        }
    }

    @Test
    fun pcStatusBecomesMetersThatWarnWhenStrained() {
        val meters = { battery: PcBattery?, disk: Long -> PcStatus(false, 0, 17, 9, 10, disk, 10, battery, "wifi").meters() }
        assertEquals(
            listOf(PcMeter(UiText(R.string.info_cpu), 17, false), PcMeter(UiText(R.string.info_memory), 90, true), PcMeter(UiText(R.string.info_drive), 40, false), PcMeter(UiText(R.string.info_battery), 15, true)),
            meters(PcBattery(15, false), 6),
        )
        assertEquals(PcMeter(UiText(R.string.info_battery), 15, false), meters(PcBattery(15, true), 6).last())
        assertEquals(PcMeter(UiText(R.string.info_drive), 100, true), meters(null, 0).last())
        assertEquals(1, PcStatus(false, 0, 5, 0, 0, 0, 0, null, "none").meters().size)
    }

    @Test
    fun pcDetailsBecomeShortLabelledRows() {
        val rows = pcRows(parseMessage("""{"t":"pcInfo","name":"Scratch PC","windows":"Windows 11 24H2","battery":{"level":80,"charging":true},"uptimeSeconds":11100,"app":"1.3.0","note":"ignored"}""")!!.second)
        assertEquals(
            listOf(
                UiText(R.string.info_name) to UiText(R.string.info_verbatim, listOf("Scratch PC")),
                UiText(R.string.info_windows) to UiText(R.string.info_verbatim, listOf("Windows 11 24H2")),
                UiText(R.string.info_battery) to UiText(R.string.info_battery_level_charging, listOf("80")),
                UiText(R.string.info_up_for) to UiText(R.string.info_uptime_hours, listOf(3L, 5L)),
                UiText(R.string.info_duet) to UiText(R.string.info_verbatim, listOf("1.3.0")),
            ),
            rows,
        )
        assertEquals(listOf(UiText(R.string.info_name) to UiText(R.string.info_verbatim, listOf("x".repeat(120)))), pcRows(parseMessage("""{"t":"pcInfo","name":"${"x".repeat(500)}"}""")!!.second))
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
