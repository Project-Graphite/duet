package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.Continue
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.util.concurrent.TimeUnit
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

internal class Uploads {
    private val known = object : LinkedHashMap<String, Upload>() {
        override fun removeEldestEntry(eldest: Map.Entry<String, Upload>) = size > REMEMBERED
    }

    fun open(id: String, conversation: Conversation, first: Stream.Wire) =
        Upload(conversation, first).also { synchronized(known) { known[id] = it } }

    fun find(id: String, conversation: Conversation) = synchronized(known) { known[id]?.takeIf { it.conversation === conversation } }

    fun over(conversation: Conversation) = synchronized(known) { known.values.filter { it.conversation === conversation } }.forEach(Upload::stopWaiting)

    private companion object {
        const val REMEMBERED = 32
    }
}

internal class Upload(val conversation: Conversation, first: Stream.Wire) {
    private val lock = ReentrantLock()
    private val joined = lock.newCondition()
    private var wire: Stream.Wire? = first
    private var received = 0L
    private var waits = true
    private var done = false
    private val answer = ByteArrayOutputStream()

    val input = object : InputStream() {
        override fun read(): Int {
            val byte = ByteArray(1)
            return if (read(byte, 0, 1) == -1) -1 else byte[0].toInt() and 0xff
        }

        override fun read(buffer: ByteArray, offset: Int, length: Int): Int {
            while (true) {
                val active = connected() ?: return -1
                val read = try {
                    active.input.read(buffer, offset, length)
                } catch (lost: IOException) {
                    -1
                }
                lock.withLock {
                    if (read != -1 && wire === active) {
                        received += read
                        return read
                    }
                    drop(active)
                }
            }
        }
    }

    val output = object : OutputStream() {
        override fun write(byte: Int) = write(byteArrayOf(byte.toByte()))

        override fun write(buffer: ByteArray, offset: Int, length: Int) = lock.withLock {
            answer.write(buffer, offset, length)
            sending { it.write(buffer, offset, length) }
        }

        override fun flush() = lock.withLock { sending { it.flush() } }
    }

    suspend fun rejoin(next: Stream.Wire) {
        val over = lock.withLock {
            wire?.let(::drop)
            next.output.writeMessage(Continue(received))
            next.output.write(answer.toByteArray())
            next.output.flush()
            if (!done) {
                wire = next
                joined.signalAll()
            }
            done
        }
        if (!over) next.dropped.join()
    }

    fun finish() = lock.withLock {
        done = true
        wire?.dropped?.complete()
    }

    fun stopWaiting() = lock.withLock {
        waits = false
        joined.signalAll()
    }

    private fun connected(): Stream.Wire? = lock.withLock {
        var left = TimeUnit.MILLISECONDS.toNanos(HOLD_MILLIS)
        while (wire == null && waits && left > 0) left = joined.awaitNanos(left)
        wire
    }

    private inline fun sending(send: (OutputStream) -> Unit) {
        val active = wire ?: return
        try {
            send(active.output)
        } catch (lost: IOException) {
            drop(active)
        }
    }

    private fun drop(lost: Stream.Wire) {
        if (wire === lost) wire = null
        lost.dropped.complete()
        lost.connection.close()
    }
}
