package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.feature.camera.CameraReady
import com.projectgraphite.duet.feature.camera.Facing
import kotlinx.serialization.SerializationException
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.IOException
import java.io.OutputStream
import java.nio.ByteBuffer
import java.util.concurrent.CountDownLatch
import kotlin.concurrent.thread

class StreamTest {
    private val sent = ByteArrayOutputStream()
    private var closed = false
    private val closer = Closeable { closed = true }

    private fun stream(fromPc: String = "") = Stream(ByteArrayInputStream(fromPc.toByteArray(Charsets.UTF_8)), sent, closer)

    @Test
    fun handshakeIsPendingLinesThenReady() {
        val stream = stream()
        stream.pending("permission")
        stream.pending("tap")
        stream.ready(CameraReady("h264", 1280, 720, 30, Facing.Back, listOf(Facing.Back, Facing.Front), listOf(30, 60)))
        assertEquals(
            """{"reason":"permission","t":"streamPending"}""" + "\n" +
                """{"reason":"tap","t":"streamPending"}""" + "\n" +
                """{"codec":"h264","width":1280,"height":720,"fps":30,"facing":"back","facings":["back","front"],"rates":[30,60],"t":"streamReady"}""" + "\n",
            sent.toString(Charsets.UTF_8.name()),
        )
    }

    @Test
    fun rejectionIsOneLineAndCloses() {
        val stream = stream()
        stream.reject("busy")
        assertEquals("""{"reason":"busy","t":"rejected"}""" + "\n", sent.toString(Charsets.UTF_8.name()))
        assertTrue(closed)
        assertEquals("rejected busy, answer sent", stream.endedBy)
    }

    @Test
    fun packetIsFlagsPtsLengthPayloadBigEndian() {
        stream().packet(Stream.CODEC_CONFIG or Stream.KEY_FRAME, -2, byteArrayOf(0, 0, 0, 1, 0x67))
        val bytes = ByteBuffer.wrap(sent.toByteArray())
        assertEquals(3, bytes.get().toInt())
        assertEquals(-2L, bytes.getLong())
        assertEquals(5, bytes.getInt())
        assertArrayEquals(byteArrayOf(0, 0, 0, 1, 0x67), ByteArray(5).also { bytes.get(it) })
        assertEquals(0, bytes.remaining())
    }

    @Test
    fun emptyPayloadIsAHeaderOnly() {
        stream().packet(0, 33_333, ByteArray(0))
        assertArrayEquals(byteArrayOf(0, 0, 0, 0, 0, 0, 0, 0x82.toByte(), 0x35, 0, 0, 0, 0), sent.toByteArray())
    }

    @Test
    fun endPacketCarriesTheReasonAndCloses() {
        val stream = stream()
        stream.end("camera-lost", "camera disconnected")
        val bytes = ByteBuffer.wrap(sent.toByteArray())
        assertEquals(Stream.END_OF_STREAM, bytes.get().toInt())
        assertEquals(0L, bytes.getLong())
        assertEquals(11, bytes.getInt())
        assertEquals("camera-lost", String(ByteArray(11).also { bytes.get(it) }, Charsets.UTF_8))
        assertTrue(closed)
        assertEquals("camera disconnected, end packet camera-lost sent", stream.endedBy)
    }

    @Test
    fun stopBeforeReadyDeclinesAndAfterReadyEnds() {
        val pending = stream()
        pending.stop("phone Disconnect")
        assertEquals("""{"reason":"declined","t":"rejected"}""" + "\n", sent.toString(Charsets.UTF_8.name()))
        assertEquals("phone Disconnect, rejected declined sent", pending.endedBy)
        sent.reset()
        val streaming = stream()
        streaming.ready(CameraReady("h264", 640, 480, 30, Facing.Back, listOf(Facing.Back), listOf(30)))
        sent.reset()
        streaming.stop("service stop")
        assertEquals(Stream.END_OF_STREAM, sent.toByteArray()[0].toInt())
        assertEquals("stopped-on-phone", String(sent.toByteArray(), 13, sent.size() - 13, Charsets.UTF_8))
        assertEquals("service stop, end packet stopped-on-phone sent", streaming.endedBy)
    }

    @Test
    fun anEndPacketThatCannotBeWrittenIsRecordedAndStillCloses() {
        val stream = Stream(ByteArrayInputStream(ByteArray(0)), object : OutputStream() {
            override fun write(byte: Int) = throw IOException("Broken pipe")
        }, closer)
        assertThrows(IOException::class.java) { stream.end("stopped-on-phone", "service stop") }
        assertTrue(closed)
        assertEquals("service stop, end packet stopped-on-phone not sent (IOException: Broken pipe)", stream.endedBy)
    }

    @Test
    fun theFirstCauseIsKept() {
        val stream = stream()
        stream.close("write error SocketException: Connection reset")
        stream.reject("timeout")
        assertEquals("write error SocketException: Connection reset", stream.endedBy)
    }

    @Test
    fun aStopWaitingBehindAWriteOwnsTheCauseBeforeTheSocketFails() {
        val writing = CountDownLatch(1)
        val release = CountDownLatch(1)
        val stream = Stream(ByteArrayInputStream(ByteArray(0)), object : OutputStream() {
            override fun write(byte: Int) {
                writing.countDown()
                release.await()
            }
        }, closer)
        val writer = thread { stream.packet(0, 0, ByteArray(0)) }
        writing.await()
        val stopper = thread { stream.stop("service stop") }
        val deadline = System.nanoTime() + 5_000_000_000
        while (stream.endedBy == null && System.nanoTime() < deadline) Thread.yield()
        stream.close("read error SocketException: Socket closed")
        release.countDown()
        writer.join(5_000)
        stopper.join(5_000)
        assertEquals("service stop, rejected declined sent", stream.endedBy)
    }

    @Test
    fun controlLinesAreReadUntilThePcCloses() {
        val received = mutableListOf<String>()
        stream("{\"t\":\"keyframe\"}\nnot json\n{\"t\":\"bitrate\",\"value\":2000000}\n{\"t\":\"facing\",\"value\":\"front\"}\n")
            .controls { type, body -> received += "$type ${body["value"] ?: ""}".trim() }
        assertEquals(listOf("keyframe", "bitrate 2000000", "facing \"front\""), received)
    }

    @Test
    fun malformedControlBodiesAreSkipped() {
        val received = mutableListOf<String>()
        stream("{\"t\":\"bitrate\"}\n{\"t\":\"keyframe\"}\n").controls { type, _ ->
            if (type == "bitrate") throw SerializationException("missing value")
            received += type
        }
        assertEquals(listOf("keyframe"), received)
    }
}
