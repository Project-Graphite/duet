package com.projectgraphite.duet.feature.calls

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.boolean
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class CallsMessagesTest {
    private fun encoded(line: String) = parseMessage(line)!!.second

    @Test
    fun aRingingStateCarriesThePhotoAndWhatThePhoneCanDo() {
        val body: JsonObject = encoded(DuetJson.encodeToString(CallState("ringing", "+15550100", "Ada", "abc", controls = true, silence = false)))
        assertEquals("callState", (body["t"] as JsonPrimitive).content)
        assertEquals("abc", (body["photo"] as JsonPrimitive).content)
        assertTrue((body["controls"] as JsonPrimitive).boolean)
        assertEquals(false, (body["silence"] as JsonPrimitive).boolean)
    }

    @Test
    fun anIdleStateStillNamesNothingExtra() {
        val body = encoded(DuetJson.encodeToString(CallState("idle", "", "")))
        assertEquals("", (body["photo"] as JsonPrimitive).content)
        assertEquals(false, (body["controls"] as JsonPrimitive).boolean)
    }

    @Test
    fun aMissedCallAndAControlResultKeepTheirShape() {
        val missed = encoded(DuetJson.encodeToString(CallMissed("+15550100", "Ada", 1234L))).jsonObject
        assertEquals("callMissed", (missed["t"] as JsonPrimitive).content)
        assertEquals("1234", (missed["date"] as JsonPrimitive).content)
        val result = encoded(DuetJson.encodeToString(CallResult("end", false, "no-access")))
        assertEquals("callResult", (result["t"] as JsonPrimitive).content)
        assertEquals("no-access", (result["error"] as JsonPrimitive).content)
    }
}
