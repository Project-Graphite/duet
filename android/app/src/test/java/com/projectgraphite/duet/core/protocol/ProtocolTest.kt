package com.projectgraphite.duet.core.protocol

import com.projectgraphite.duet.feature.battery.Battery
import com.projectgraphite.duet.feature.clipboard.Clipboard
import com.projectgraphite.duet.feature.files.FileOffer
import com.projectgraphite.duet.feature.files.FileSaved
import com.projectgraphite.duet.feature.notifications.NotificationPosted
import com.projectgraphite.duet.feature.notifications.NotificationRemoved
import com.projectgraphite.duet.feature.ring.RingState
import com.projectgraphite.duet.feature.audio.AudioRequest
import com.projectgraphite.duet.feature.audio.AudioState
import com.projectgraphite.duet.feature.grants.AdbPort
import com.projectgraphite.duet.feature.screen.ScreenRequest
import kotlinx.serialization.SerializationException
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Base64

class ProtocolTest {
    @Test
    fun pairingCodeMatchesSharedVector() {
        assertEquals(EXPECTED_CODE, PairingCode.compute(CERTIFICATE, PC_NONCE, ByteArray(16)))
    }

    @Test
    fun pairingCodeReadsFirstDigestBytesAsUnsigned() {
        assertEquals("929258", PairingCode.compute(CERTIFICATE, PC_NONCE, ByteArray(16) { 1 }))
    }

    @Test
    fun pairingCodeKeepsLeadingZero() {
        assertEquals("093705", PairingCode.compute(CERTIFICATE, PC_NONCE, ByteArray(16) { 12 }))
    }

    @Test
    fun revealMustMatchCommit() {
        val commit = Base64.getDecoder().decode("nHROQ5ObeanA0/7d5D2kCs8K5m0cOhnTHc5ErZSGlUE=")
        assertTrue(PairingCode.revealMatches(commit, PC_NONCE))
        assertFalse(PairingCode.revealMatches(commit, ByteArray(16) { 0x11 }))
        assertFalse(PairingCode.revealMatches(commit.copyOf(16), PC_NONCE))
    }

    @Test
    fun announceEncodesWithType() {
        val json = DuetJson.encodeToString(Announce("b41e", "Example Phone", "EX-1000", "samsung", 47821))
        assertEquals("""{"id":"b41e","name":"Example Phone","model":"EX-1000","manufacturer":"samsung","port":47821,"v":1,"t":"announce"}""", json)
    }

    @Test
    fun announceCarriesFlagsOnlyWhenSet() {
        val json = DuetJson.encodeToString(Announce("b41e", "Example Phone", "EX-1000", "samsung", 47821, disconnected = true, resume = true))
        assertEquals("""{"id":"b41e","name":"Example Phone","model":"EX-1000","manufacturer":"samsung","port":47821,"disconnected":true,"resume":true,"v":1,"t":"announce"}""", json)
    }

    @Test
    fun adbPortKeepsANullPort() {
        assertEquals("""{"tlsPort":37411,"t":"adb"}""", DuetJson.encodeToString(AdbPort(37411)))
        assertEquals("""{"tlsPort":null,"t":"adb"}""", DuetJson.encodeToString(AdbPort(null)))
    }

    @Test
    fun notificationUsesPackageField() {
        val json = DuetJson.encodeToString(NotificationPosted("k", "com.whatsapp", "WhatsApp", "Sam", "On my way", 1795000000000))
        assertEquals("""{"key":"k","package":"com.whatsapp","app":"WhatsApp","title":"Sam","text":"On my way","time":1795000000000,"actions":[],"icon":"com.whatsapp","conversation":false,"t":"notification"}""", json)
    }

    @Test
    fun outgoingMessagesKeepTheirWireShape() {
        assertEquals("""{"state":"ready","t":"bluetooth"}""", DuetJson.encodeToString(Bluetooth(BluetoothState.Ready)))
        assertEquals("""{"state":"off","t":"bluetooth"}""", DuetJson.encodeToString(Bluetooth(BluetoothState.Off)))
        assertEquals("""{"state":"denied","t":"bluetooth"}""", DuetJson.encodeToString(Bluetooth(BluetoothState.Denied)))
        assertEquals("""{"state":"unsupported","t":"bluetooth"}""", DuetJson.encodeToString(Bluetooth(BluetoothState.Unsupported)))
        assertEquals("""{"ringing":true,"t":"ringState"}""", DuetJson.encodeToString(RingState(true)))
        assertEquals("""{"ringing":false,"t":"ringState"}""", DuetJson.encodeToString(RingState(false)))
        assertEquals("""{"nonce":"AAAA","t":"pairNonce"}""", DuetJson.encodeToString(PairNonce("AAAA")))
        assertEquals("""{"reason":"busy","t":"rejected"}""", DuetJson.encodeToString(Rejected("busy")))
        assertEquals("""{"token":"AAAA","t":"paired"}""", DuetJson.encodeToString(Paired("AAAA")))
        assertEquals("""{"level":82,"charging":true,"t":"battery"}""", DuetJson.encodeToString(Battery(82, true)))
        assertEquals("""{"t":"pong"}""", DuetJson.encodeToString(Pong()))
        assertEquals("""{"t":"disconnect"}""", DuetJson.encodeToString(Disconnect()))
        assertEquals("""{"t":"unpaired"}""", DuetJson.encodeToString(Unpaired()))
        assertEquals("""{"text":"hi","t":"clipboard"}""", DuetJson.encodeToString(Clipboard("hi")))
        assertEquals("""{"on":true,"t":"audioRequest"}""", DuetJson.encodeToString(AudioRequest(true)))
        assertEquals("""{"on":false,"t":"screenRequest"}""", DuetJson.encodeToString(ScreenRequest(false)))
        assertEquals("""{"key":"k","t":"notificationRemoved"}""", DuetJson.encodeToString(NotificationRemoved("k")))
        assertEquals("""{"id":"c2","name":"a.jpg","size":3,"mime":"image/jpeg","t":"fileOffer"}""", DuetJson.encodeToString(FileOffer("c2", "a.jpg", 3, "image/jpeg")))
        assertEquals("""{"name":"a.pdf","t":"fileSaved"}""", DuetJson.encodeToString(FileSaved("a.pdf")))
        assertEquals(
            """{"id":"b41e","name":"Example Phone","model":"EX-1000","manufacturer":"samsung","android":"16","sdk":36,"app":"1.1.0","v":1,"t":"welcome"}""",
            DuetJson.encodeToString(Welcome("b41e", "Example Phone", "EX-1000", "samsung", "16", 36, "1.1.0")),
        )
    }

    @Test
    fun helloDecodesIgnoringUnknownFields() {
        val (type, body) = parseMessage("""{"t":"hello","v":1,"pcId":"7f3c","pcName":"DESKTOP-EXAMPLE","token":"AAAA","app":"1.0.0","extra":true}""")!!
        assertEquals("hello", type)
        assertEquals(Hello(1, "7f3c", "DESKTOP-EXAMPLE", "AAAA", "1.0.0"), body.decode<Hello>())
    }

    @Test
    fun pairCarriesCommitAndRevealCarriesNonce() {
        val (_, pair) = parseMessage("""{"t":"pair","v":1,"pcId":"7f3c","pcName":"DESKTOP-EXAMPLE","commit":"nHRO"}""")!!
        assertEquals(PairRequest(1, "7f3c", "DESKTOP-EXAMPLE", "nHRO"), pair.decode<PairRequest>())
        val (type, reveal) = parseMessage("""{"t":"pairReveal","nonce":"EBAQ"}""")!!
        assertEquals("pairReveal", type)
        assertEquals("EBAQ", reveal.decode<PairReveal>().nonce)
    }

    @Test
    fun pairFromAnOlderPcHasNoCommit() {
        val (_, body) = parseMessage("""{"t":"pair","v":1,"pcId":"7f3c","pcName":"DESKTOP-EXAMPLE","nonce":"EBAQ"}""")!!
        assertNull(body.decode<PairRequest>().commit)
    }

    @Test
    fun pairWithoutPcIdIsMalformed() {
        val (_, body) = parseMessage("""{"t":"pair","v":1,"pcName":"DESKTOP-EXAMPLE","commit":"nHRO"}""")!!
        assertThrows(SerializationException::class.java) { body.decode<PairRequest>() }
    }

    @Test
    fun newRejectionReasonsKeepTheirWireShape() {
        assertEquals("""{"reason":"storage-permission","t":"rejected"}""", DuetJson.encodeToString(Rejected("storage-permission")))
        assertEquals("""{"reason":"save-failed","t":"rejected"}""", DuetJson.encodeToString(Rejected("save-failed")))
    }

    @Test
    fun audioStateErrorIsOptional() {
        val (_, body) = parseMessage("""{"t":"audioState","state":"on"}""")!!
        val state = body.decode<AudioState>()
        assertEquals("on", state.state)
        assertNull(state.error)
        assertNull(state.via)
    }

    @Test
    fun audioStateCarriesVia() {
        val (_, body) = parseMessage("""{"t":"audioState","state":"on","via":"bluetooth"}""")!!
        assertEquals(AudioState("on", "bluetooth"), body.decode<AudioState>())
        val (_, failed) = parseMessage("""{"t":"audioState","state":"idle","error":"needs-wifi"}""")!!
        assertEquals(AudioState("idle", error = "needs-wifi"), failed.decode<AudioState>())
    }

    @Test
    fun malformedLinesAreIgnored() {
        assertNull(parseMessage("not json"))
        assertNull(parseMessage("""{"mode":"audio"}"""))
        assertNull(parseMessage("""{"t":{}}"""))
        assertNull(parseMessage("""{"t":[1]}"""))
    }

    private companion object {
        val CERTIFICATE = ByteArray(32) { it.toByte() }
        val PC_NONCE = ByteArray(16) { 0x10 }
        const val EXPECTED_CODE = "470142"
    }
}
