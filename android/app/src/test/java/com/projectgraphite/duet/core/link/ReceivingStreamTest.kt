package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.feature.pcscreen.PcScreenReady
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.BufferedInputStream
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.EOFException
import java.io.IOException
import java.nio.ByteBuffer

class ReceivingStreamTest {
    @Test
    fun keepsBufferedPacketsAfterTheOpeningLineAndWritesOnlyJson() {
        val packet = byteArrayOf(2, 0, 0, 0, 0, 0, 0, 0x82.toByte(), 0x35, 0, 0, 0, 3, 1, 2, 3)
        val input = BufferedInputStream(ByteArrayInputStream("{\"t\":\"pcScreen\"}\n".encodeToByteArray() + packet))
        assertEquals("""{"t":"pcScreen"}""", input.readLineUtf8())
        val sent = ByteArrayOutputStream()
        var closed = false
        val stream = Stream(input, sent, Closeable { closed = true }, receiving = true)
        stream.ready(PcScreenReady())
        val read = requireNotNull(stream.readPacket())
        assertEquals(Stream.KEY_FRAME, read.flags)
        assertEquals(33_333L, read.pts)
        assertArrayEquals(byteArrayOf(1, 2, 3), read.payload)
        assertNull(stream.readPacket())
        stream.sendLine("""{"t":"keyframe"}""")
        stream.stop("viewer closed")
        assertTrue(closed)
        assertEquals("{\"t\":\"streamReady\"}\n{\"t\":\"keyframe\"}\n", sent.toString(Charsets.UTF_8.name()))
    }

    @Test
    fun rejectsTruncationAndInvalidLength() {
        assertThrows(EOFException::class.java) { stream(byteArrayOf(1)).readPacket() }
        assertThrows(EOFException::class.java) { stream(header(2) + byteArrayOf(0)).readPacket() }
        assertThrows(IOException::class.java) { stream(header(Stream.MAX_PACKET_BYTES + 1)).readPacket() }
        assertThrows(IOException::class.java) { stream(header(-1)).readPacket() }
        assertEquals(0, stream(header(0)).readPacket()?.payload?.size)
    }

    private fun header(length: Int) = ByteBuffer.allocate(13).put(0.toByte()).putLong(0).putInt(length).array()

    private fun stream(bytes: ByteArray) = Stream(ByteArrayInputStream(bytes), ByteArrayOutputStream(), Closeable {}, receiving = true)
}
