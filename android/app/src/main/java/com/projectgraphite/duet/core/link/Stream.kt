package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.StreamPending
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.coroutines.Job
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonObject
import java.io.Closeable
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.ProtocolException
import java.util.concurrent.atomic.AtomicReference
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

class Stream(
    input: InputStream, output: OutputStream, connection: Closeable,
    private val receiving: Boolean = false, route: RouteKind = RouteKind.WiFi, internal val id: String? = null,
) {
    internal class Wire(input: InputStream, output: OutputStream, val connection: Closeable, val route: RouteKind) {
        val input = DataInputStream(input)
        val output = DataOutputStream(output)
        val dropped = Job()

        fun reject(reason: String) = output.writeMessage(Rejected(reason))
    }

    private val wires = ReentrantLock()
    private val joined = wires.newCondition()
    @Volatile private var wire: Wire? = Wire(input, output, connection, route)
    @Volatile private var closed = false
    private val cause = AtomicReference<String?>(null)
    @Volatile private var outcome: String? = null
    private var binary = false
    private var answer = DuetJson.encodeToString(StreamPending("other"))
    private var keyed = false
    private var gap = false
    private var missedConfig: ByteArray? = null

    @Volatile var route = route
        private set

    @Volatile internal var endReason = STOPPED_ON_PHONE
        private set

    val endedBy: String? get() = cause.get()?.let { first -> outcome?.let { "$first, $it" } ?: first }

    @Synchronized
    fun pending(reason: String) {
        answer = DuetJson.encodeToString(StreamPending(reason))
        sendLine(answer)
    }

    inline fun <reified T> ready(message: T) = readyLine(DuetJson.encodeToString(message))

    @PublishedApi
    @Synchronized
    internal fun readyLine(line: String) {
        answer = line
        binary = !receiving
        sendLine(line)
    }

    @Synchronized
    internal fun sendLine(line: String) {
        val active = wire ?: return
        try {
            active.output.writeLine(line)
        } catch (failed: IOException) {
            if (!drop(active)) throw failed
        }
    }

    internal fun readPacket(): StreamPacket? = reading { input ->
        val flags = input.read()
        if (flags == -1) return@reading null
        val pts = input.readLong()
        val length = input.readInt()
        if (length !in 0..MAX_PACKET_BYTES) throw ProtocolException("Invalid stream packet length $length")
        StreamPacket(flags, pts, ByteArray(length).also { input.readFully(it) })
    }

    @Synchronized
    fun packet(flags: Int, pts: Long, payload: ByteArray) {
        if (flags and KEY_FRAME != 0) keyed = true
        val active = wire ?: return missed(flags, payload)
        if (gap && flags and (CODEC_CONFIG or KEEP_ALIVE) == 0 && keyed && flags and KEY_FRAME == 0) return
        try {
            missedConfig?.let { active.output.writePacket(CODEC_CONFIG, 0, it) }
            missedConfig = null
            active.output.writePacket(flags, pts, payload)
            if (flags and (CODEC_CONFIG or KEEP_ALIVE) == 0) gap = false
        } catch (failed: IOException) {
            if (!drop(active)) throw failed
            missed(flags, payload)
        }
    }

    private fun missed(flags: Int, payload: ByteArray) {
        gap = true
        if (flags and CODEC_CONFIG != 0) missedConfig = payload
    }

    internal suspend fun rejoin(next: Wire) {
        wire?.let(::drop)
        synchronized(this) {
            if (closed) return next.reject(endReason)
            next.output.writeLine(answer)
            gap = true
            wires.withLock {
                if (closed) return
                route = next.route
                wire = next
                joined.signalAll()
            }
        }
        next.dropped.join()
    }

    private fun connected() = wire ?: throw IOException("The stream has no connection")

    private fun drop(lost: Wire): Boolean {
        wires.withLock {
            if (id == null || closed) return false
            if (wire === lost) wire = null
        }
        lost.dropped.complete()
        lost.connection.close()
        return true
    }

    private inline fun <T : Any> reading(read: (DataInputStream) -> T?): T? {
        while (true) {
            val active = wires.withLock {
                while (wire == null && !closed) joined.await()
                wire
            } ?: return null
            try {
                read(active.input)?.let { return it }
                if (!drop(active)) return null
            } catch (failed: IOException) {
                if (failed is ProtocolException || !drop(active)) throw failed
            }
        }
    }

    private fun shut() {
        val last = wires.withLock {
            closed = true
            joined.signalAll()
            wire
        } ?: return
        last.dropped.complete()
        last.connection.close()
    }

    fun reject(reason: String) {
        endReason = reason
        val first = record("rejected $reason")
        synchronized(this) { deliver(first, "answer") { connected().output.writeMessage(Rejected(reason)) } }
    }

    fun end(reason: String, cause: String) {
        endReason = reason
        val first = record(cause)
        synchronized(this) { endPacket(first, reason) }
    }

    fun stop(cause: String) {
        if (receiving) return close(cause)
        val first = record(cause)
        synchronized(this) {
            if (binary) return endPacket(first, STOPPED_ON_PHONE)
            endReason = "declined"
            deliver(first, "rejected declined") { connected().output.writeMessage(Rejected("declined")) }
        }
    }

    fun close(cause: String) {
        record(cause)
        shut()
    }

    fun controls(handle: (type: String, body: JsonObject) -> Unit) {
        while (true) {
            val (type, body) = parseMessage(reading { it.readLineUtf8() } ?: return) ?: continue
            try {
                handle(type, body)
            } catch (malformed: SerializationException) {
                continue
            }
        }
    }

    private fun endPacket(first: Boolean, reason: String) =
        deliver(first, "end packet $reason") { connected().output.writePacket(END_OF_STREAM, 0, reason.toByteArray(Charsets.UTF_8)) }

    private inline fun deliver(first: Boolean, what: String, write: () -> Unit) {
        try {
            write()
            if (first) outcome = "$what sent"
        } catch (failed: IOException) {
            if (first) outcome = "$what not sent (${failed.summary()})"
            throw failed
        } finally {
            shut()
        }
    }

    private fun record(text: String) = cause.compareAndSet(null, text)

    companion object {
        const val CODEC_CONFIG = 1
        const val KEY_FRAME = 2
        const val END_OF_STREAM = 4
        const val CURSOR_SHAPE = 8
        const val KEEP_ALIVE = 16
        internal const val STOPPED_ON_PHONE = "stopped-on-phone"
        internal const val MAX_PACKET_BYTES = 4 * 1024 * 1024
    }
}

private fun DataOutputStream.writeLine(line: String) {
    write((line + "\n").toByteArray(Charsets.UTF_8))
    flush()
}

private fun DataOutputStream.writePacket(flags: Int, pts: Long, payload: ByteArray) {
    writeByte(flags)
    writeLong(pts)
    writeInt(payload.size)
    write(payload)
    flush()
}

internal data class StreamPacket(val flags: Int, val pts: Long, val payload: ByteArray)
