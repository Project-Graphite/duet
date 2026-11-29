package com.projectgraphite.duet.core.media

import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.link.StreamPacket
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.IOException

class AvcPacketsTest {
    private val sps = byteArrayOf(0, 0, 0, 1, 0x67, 0x12)
    private val pps = byteArrayOf(0, 0, 1, 0x68, 0x34)

    @Test
    fun configuresFromAnnexBAndWaitsForAKeyFrameAfterRecovery() {
        val sink = RecordingSink()
        var requested = 0
        val decoder = AvcPackets(sink) { requested++ }
        decoder.accept(frame(1, key = true))
        decoder.accept(StreamPacket(Stream.CODEC_CONFIG, 0, sps + pps))
        assertArrayEquals(sps, sink.configs.single().first)
        assertArrayEquals(byteArrayOf(0) + pps, sink.configs.single().second)
        decoder.accept(frame(2))
        decoder.accept(frame(3, key = true))
        sink.blocked = true
        decoder.accept(frame(4))
        assertEquals(1, requested)
        assertEquals(2, sink.configs.size)
        decoder.accept(StreamPacket(Stream.CODEC_CONFIG, 0, sps + pps))
        decoder.accept(frame(5))
        sink.blocked = false
        decoder.accept(frame(6, key = true))
        decoder.accept(frame(7))
        assertEquals(listOf(3L to true, 4L to false, 6L to true, 7L to false), sink.frames)
        assertEquals(2, sink.configs.size)
    }

    @Test
    fun rejectsAnIncompleteCodecConfigAndStopsAfterFailedRecovery() {
        val sink = RecordingSink()
        val decoder = AvcPackets(sink) {}
        assertThrows(IOException::class.java) { decoder.accept(StreamPacket(Stream.CODEC_CONFIG, 0, sps)) }
        decoder.accept(StreamPacket(Stream.CODEC_CONFIG, 0, sps + pps))
        sink.blocked = true
        decoder.accept(frame(1, key = true))
        assertThrows(IOException::class.java) { decoder.accept(frame(2, key = true)) }
    }

    private fun frame(pts: Long, key: Boolean = false) =
        StreamPacket(if (key) Stream.KEY_FRAME else 0, pts, byteArrayOf(0, 0, 1, 0x65))

    private class RecordingSink : AvcSink {
        val configs = mutableListOf<Pair<ByteArray, ByteArray>>()
        val frames = mutableListOf<Pair<Long, Boolean>>()
        var blocked = false

        override fun configure(sps: ByteArray, pps: ByteArray) {
            configs += sps to pps
        }

        override fun frame(payload: ByteArray, pts: Long, key: Boolean): Boolean {
            frames += pts to key
            return !blocked
        }
    }
}
