package com.projectgraphite.duet.protocol

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class ProtocolTest {
    @Test
    fun pairingCodeMatchesSharedVector() {
        val certificate = ByteArray(32) { it.toByte() }
        val nonce = ByteArray(16) { 0x10 }
        assertEquals(EXPECTED_CODE, PairingCode.compute(certificate, nonce))
    }

    @Test
    fun announceEncodesWithType() {
        val json = DuetJson.encodeToString(Announce("b41e", "Galaxy S24", "SM-S921B", "samsung", 47821))
        assertEquals("""{"id":"b41e","name":"Galaxy S24","model":"SM-S921B","manufacturer":"samsung","port":47821,"v":1,"t":"announce"}""", json)
    }

    @Test
    fun adbStateKeepsNullPorts() {
        val json = DuetJson.encodeToString(AdbState(wirelessDebugging = true, canEnable = false, tlsPort = 37411, pairingPort = null))
        assertEquals("""{"wirelessDebugging":true,"canEnable":false,"tlsPort":37411,"pairingPort":null,"t":"adb"}""", json)
    }

    @Test
    fun notificationUsesPackageField() {
        val json = DuetJson.encodeToString(NotificationPosted("k", "com.whatsapp", "WhatsApp", "Sam", "On my way", 1795000000000))
        assertEquals("""{"key":"k","package":"com.whatsapp","app":"WhatsApp","title":"Sam","text":"On my way","time":1795000000000,"t":"notification"}""", json)
    }

    @Test
    fun helloDecodesIgnoringUnknownFields() {
        val (type, body) = parseMessage("""{"t":"hello","v":1,"pcId":"7f3c","pcName":"DESKTOP-AMR","token":"AAAA","app":"1.0.0","extra":true}""")!!
        assertEquals("hello", type)
        assertEquals(Hello(1, "7f3c", "DESKTOP-AMR", "AAAA", "1.0.0"), body.decode<Hello>())
    }

    @Test
    fun streamStateErrorIsOptional() {
        val (_, body) = parseMessage("""{"t":"streamState","mode":"audio"}""")!!
        val state = body.decode<StreamState>()
        assertEquals("audio", state.mode)
        assertNull(state.error)
    }

    @Test
    fun malformedLinesAreIgnored() {
        assertNull(parseMessage("not json"))
        assertNull(parseMessage("""{"mode":"audio"}"""))
    }

    private companion object {
        const val EXPECTED_CODE = "941985"
    }
}
