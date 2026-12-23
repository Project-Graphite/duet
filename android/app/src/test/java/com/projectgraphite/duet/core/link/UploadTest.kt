package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertSame
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory
import kotlin.concurrent.thread

class UploadTest {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val conversation = Conversation("7f3c", "one", Session(SSLSocketFactory.getDefault().createSocket() as SSLSocket, ByteArrayOutputStream(), "7f3c", RouteKind.WiFi, scope))
    private val file = ByteArray(200_000) { (it * 7).toByte() }

    @After
    fun stop() = scope.cancel()

    private class Line(bytes: ByteArray) {
        val sent = ByteArrayOutputStream()
        @Volatile var closed = false
        val wire = Stream.Wire(ByteArrayInputStream(bytes), sent, { closed = true }, RouteKind.WiFi)

        override fun toString(): String = sent.toString(Charsets.UTF_8.name())
    }

    private fun until(condition: () -> Boolean) {
        while (!condition()) Thread.sleep(5)
    }

    @Test(timeout = 10_000)
    fun anUploadContinuesFromTheLastByteAndAnswersOnTheNewConnection() {
        val first = Line(file.copyOf(70_000))
        val second = Line(file.copyOfRange(70_000, file.size))
        val upload = Upload(conversation, first.wire)
        val saved = ByteArrayOutputStream()
        val saving = thread {
            copyExactly(upload.input, saved, file.size.toLong())
            upload.output.write("saved\n".toByteArray())
            upload.output.flush()
            upload.finish()
        }
        until { first.closed }
        runBlocking { upload.rejoin(second.wire) }
        saving.join()
        assertArrayEquals(file, saved.toByteArray())
        assertEquals("""{"received":70000,"t":"continue"}""" + "\nsaved\n", second.toString())
        assertEquals("", first.toString())
    }

    @Test(timeout = 10_000)
    fun anAnswerThatWasLostIsRepeated() {
        val upload = Upload(conversation, Line(file).wire)
        copyExactly(upload.input, ByteArrayOutputStream(), file.size.toLong())
        upload.output.write("saved\n".toByteArray())
        upload.finish()
        val again = Line(ByteArray(0))
        runBlocking { upload.rejoin(again.wire) }
        assertEquals("""{"received":200000,"t":"continue"}""" + "\nsaved\n", again.toString())
    }

    @Test(timeout = 10_000)
    fun anUploadStopsWaitingWhenTheConversationIsOver() {
        val uploads = Uploads()
        val upload = uploads.open("a", conversation, Line(ByteArray(10)).wire)
        assertSame(upload, uploads.find("a", conversation))
        assertNull(uploads.find("b", conversation))
        uploads.over(conversation)
        assertThrows(IOException::class.java) { copyExactly(upload.input, ByteArrayOutputStream(), 20) }
    }

    @Test
    fun aDownloadCanStartInTheMiddleOfItsSource() {
        val source = ByteArrayInputStream(file)
        source.skipExactly(150_000)
        val sent = ByteArrayOutputStream()
        copyExactly(source, sent, 50_000)
        assertArrayEquals(file.copyOfRange(150_000, file.size), sent.toByteArray())
        assertThrows(IOException::class.java) { ByteArrayInputStream(file).skipExactly(file.size + 1L) }
    }
}
