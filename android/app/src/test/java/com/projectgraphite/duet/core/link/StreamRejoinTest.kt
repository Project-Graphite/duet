package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.InputStream
import java.io.PipedInputStream
import java.io.PipedOutputStream
import java.util.concurrent.CopyOnWriteArrayList
import kotlin.concurrent.thread

class StreamRejoinTest {
    private class Line(val input: InputStream = PipedInputStream(PipedOutputStream())) {
        val sent = ByteArrayOutputStream()
        @Volatile var closed = false

        fun close() {
            closed = true
            input.close()
        }

        fun wire(route: RouteKind) = Stream.Wire(input, sent, ::close, route)

        fun packets(after: String): List<Pair<Int, Int>> {
            val bytes = sent.toByteArray()
            assertTrue(String(bytes, Charsets.UTF_8).startsWith(after))
            val data = DataInputStream(ByteArrayInputStream(bytes, after.length, bytes.size - after.length))
            return buildList {
                while (data.available() > 0) {
                    val flags = data.read()
                    data.readLong()
                    add(flags to ByteArray(data.readInt()).also(data::readFully).first().toInt())
                }
            }
        }
    }

    private val ready = """{"t":"streamReady"}""" + "\n"

    private fun stream(line: Line, id: String? = "s1") = Stream(line.input, line.sent, line::close, id = id)

    private fun rejoin(stream: Stream, line: Line, route: RouteKind) = thread { runBlocking { stream.rejoin(line.wire(route)) } }

    private fun until(condition: () -> Boolean) {
        while (!condition()) Thread.sleep(5)
    }

    @Test(timeout = 10_000)
    fun aVideoStreamContinuesOnTheNewRouteFromACompletePicture() {
        val first = Line()
        val second = Line()
        val stream = stream(first)
        stream.readyLine(ready.trim())
        stream.packet(Stream.KEY_FRAME, 1, byteArrayOf(1))
        val joining = rejoin(stream, second, RouteKind.Away)
        until { stream.route == RouteKind.Away }
        assertTrue(first.closed)
        stream.packet(0, 2, byteArrayOf(2))
        stream.packet(Stream.CODEC_CONFIG, 0, byteArrayOf(3))
        stream.packet(Stream.KEY_FRAME, 3, byteArrayOf(4))
        stream.packet(0, 4, byteArrayOf(5))
        assertEquals(listOf(Stream.CODEC_CONFIG to 3, Stream.KEY_FRAME to 4, 0 to 5), second.packets(ready))
        stream.end("stopped-on-phone", "tile")
        joining.join()
        assertTrue(second.closed)
    }

    @Test(timeout = 10_000)
    fun soundWithoutKeyFramesContinuesAtOnce() {
        val second = Line()
        val stream = stream(Line())
        stream.readyLine(ready.trim())
        stream.packet(0, 1, byteArrayOf(1))
        val joining = rejoin(stream, second, RouteKind.WiFi)
        until { second.sent.size() > 0 && stream.route == RouteKind.WiFi }
        stream.packet(0, 2, byteArrayOf(2))
        assertEquals(listOf(0 to 2), second.packets(ready))
        stream.close("done")
        joining.join()
    }

    @Test(timeout = 10_000)
    fun controlsKeepComingFromTheNewRoute() {
        val first = Line(ByteArrayInputStream("""{"t":"keyframe"}${"\n"}""".toByteArray()))
        val second = Line(ByteArrayInputStream("""{"t":"back"}${"\n"}""".toByteArray()))
        val stream = stream(first)
        val seen = CopyOnWriteArrayList<String>()
        val controls = thread { stream.controls { type, _ -> seen += type } }
        until { first.closed }
        assertFalse(second.closed)
        rejoin(stream, second, RouteKind.Away).join()
        assertEquals(listOf("keyframe", "back"), seen)
        stream.close("done")
        controls.join()
    }

    @Test(timeout = 10_000)
    fun aStreamThatWaitsForThePersonContinuesOnTheNewRoute() {
        val second = Line()
        val stream = stream(Line())
        stream.pending("consent")
        val joining = rejoin(stream, second, RouteKind.Away)
        until { stream.route == RouteKind.Away }
        stream.readyLine(ready.trim())
        assertEquals("""{"reason":"consent","t":"streamPending"}""" + "\n" + ready, second.sent.toString("UTF-8"))
        stream.close("done")
        joining.join()
    }

    @Test(timeout = 10_000)
    fun aStreamThatGetsReadyBetweenRoutesSaysSoOnTheNewOne() {
        val first = Line(ByteArrayInputStream(ByteArray(0)))
        val second = Line()
        val stream = stream(first)
        thread(isDaemon = true) { stream.controls { _, _ -> } }
        until { first.closed }
        stream.readyLine(ready.trim())
        val joining = rejoin(stream, second, RouteKind.WiFi)
        until { stream.route == RouteKind.WiFi && second.sent.size() > 0 }
        assertEquals(ready, second.sent.toString("UTF-8"))
        stream.close("done")
        joining.join()
    }

    @Test(timeout = 10_000)
    fun aStreamThatEndedIsNotRejoined() {
        val line = Line()
        val stream = stream(Line())
        stream.readyLine(ready.trim())
        stream.close("write error")
        rejoin(stream, line, RouteKind.WiFi).join()
        assertEquals("""{"reason":"stopped-on-phone","t":"rejected"}""" + "\n", line.sent.toString("UTF-8"))
    }

    @Test(timeout = 10_000)
    fun aStreamWithoutAnIdEndsWithItsConnection() {
        val line = Line(ByteArrayInputStream(ByteArray(0)))
        val stream = stream(line, id = null)
        assertNull(stream.readPacket())
        stream.controls { _, _ -> error("no controls") }
        assertNull(stream.endedBy)
    }
}
