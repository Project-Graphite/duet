package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.Hello
import com.projectgraphite.duet.core.protocol.Received

internal const val HOLD_MILLIS = 40_000L

internal class Conversation(val pcId: String, val id: String?, first: Session) {
    private val kept = ArrayDeque<ByteArray>()
    private var keptBytes = 0
    private var confirmed = 0L
    private var whole = true
    private var received = 0L
    private var told = 0L

    @Volatile var session: Session? = first
        private set

    @Volatile var route = first.route
        private set

    fun enqueue(line: String): Boolean = synchronized(kept) {
        val frame = frameOf(line) ?: return false
        if (id == null) return session?.send(frame) == true
        kept += frame
        keptBytes += frame.size
        while (keptBytes > KEPT_BYTES) {
            whole = false
            drop()
        }
        session?.send(frame)
        true
    }

    fun continues(hello: Hello) = synchronized(kept) { whole && id != null && hello.session == id && hello.pcId == pcId }

    fun move(next: Session, confirmed: Long, welcome: (received: Long) -> String) = synchronized(kept) {
        session = next
        route = next.route
        told = received
        next.enqueue(welcome(received))
        confirm(confirmed)
        kept.forEach(next::send)
    }

    fun close() = synchronized(kept) { whole = false }

    fun hold(lost: Session) = synchronized(kept) { (id != null && whole && session === lost).also { if (it) session = null } }

    fun accept(from: Session, type: String): Boolean = synchronized(kept) {
        if (session !== from) return false
        if (id != null && type !in UNCOUNTED) {
            received++
            if (received - told >= TELL_EVERY) tell()
        }
        true
    }

    fun tell() {
        synchronized(kept) {
            if (received == told) return
            told = received
            session?.enqueue(DuetJson.encodeToString(Received(received)))
        }
    }

    fun confirm(count: Long) = synchronized(kept) {
        while (confirmed < count && kept.isNotEmpty()) drop()
    }

    private fun drop() {
        keptBytes -= kept.removeFirst().size
        confirmed++
    }

    private companion object {
        const val KEPT_BYTES = 4 * 1024 * 1024
        const val TELL_EVERY = 32
        val UNCOUNTED = setOf("hello", "welcome", "rejected", "ping", "pong", "pace", "received", "moving", "awayPipe", "awayPipeRefused")
    }
}
