package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.StreamPending
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonObject
import java.io.Closeable
import java.io.DataOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.concurrent.atomic.AtomicReference

class Stream(private val input: InputStream, output: OutputStream, private val connection: Closeable) {
    private val output = DataOutputStream(output)
    private val cause = AtomicReference<String?>(null)
    @Volatile private var outcome: String? = null
    private var binary = false

    val endedBy: String? get() = cause.get()?.let { first -> outcome?.let { "$first, $it" } ?: first }

    @Synchronized
    fun pending(reason: String) = output.writeMessage(StreamPending(reason))

    inline fun <reified T> ready(message: T) = readyLine(DuetJson.encodeToString(message))

    @PublishedApi
    @Synchronized
    internal fun readyLine(line: String) {
        output.write((line + "\n").toByteArray(Charsets.UTF_8))
        output.flush()
        binary = true
    }

    @Synchronized
    fun packet(flags: Int, pts: Long, payload: ByteArray) {
        output.writeByte(flags)
        output.writeLong(pts)
        output.writeInt(payload.size)
        output.write(payload)
        output.flush()
    }

    fun reject(reason: String) {
        val first = record("rejected $reason")
        synchronized(this) { deliver(first, "answer") { output.writeMessage(Rejected(reason)) } }
    }

    fun end(reason: String, cause: String) {
        val first = record(cause)
        synchronized(this) { endPacket(first, reason) }
    }

    fun stop(cause: String) {
        val first = record(cause)
        synchronized(this) {
            if (binary) endPacket(first, "stopped-on-phone") else deliver(first, "rejected declined") { output.writeMessage(Rejected("declined")) }
        }
    }

    fun close(cause: String) {
        record(cause)
        connection.close()
    }

    fun controls(handle: (type: String, body: JsonObject) -> Unit) {
        while (true) {
            val (type, body) = parseMessage(input.readLineUtf8() ?: return) ?: continue
            try {
                handle(type, body)
            } catch (malformed: SerializationException) {
                continue
            }
        }
    }

    private fun endPacket(first: Boolean, reason: String) =
        deliver(first, "end packet $reason") { packet(END_OF_STREAM, 0, reason.toByteArray(Charsets.UTF_8)) }

    private inline fun deliver(first: Boolean, what: String, write: () -> Unit) {
        try {
            write()
            if (first) outcome = "$what sent"
        } catch (failed: IOException) {
            if (first) outcome = "$what not sent (${failed.summary()})"
            throw failed
        } finally {
            connection.close()
        }
    }

    private fun record(text: String) = cause.compareAndSet(null, text)

    companion object {
        const val CODEC_CONFIG = 1
        const val KEY_FRAME = 2
        const val END_OF_STREAM = 4
    }
}
