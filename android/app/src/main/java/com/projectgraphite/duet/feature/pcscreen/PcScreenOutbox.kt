package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.runInterruptible
import java.util.concurrent.Semaphore
import kotlin.math.abs

internal class PcScreenOutbox {
    internal class Entry {
        var action: String? = null
        var button = "left"
        var line: String? = null
        var x = 0f
        var y = 0f
        var dx = 0f
        var dy = 0f

        fun encode(): String = line ?: action?.let { DuetJson.encodeToString(PcPointer(it, button, x, y)) }
            ?: DuetJson.encodeToString(PcScroll(x, y, dx, dy))
    }

    private val entries = Array(128) { Entry() }
    private val available = Semaphore(0)
    private var head = 0
    private var size = 0

    @Synchronized
    fun offer(line: String) = offer(null, "left", 0f, 0f, 0f, 0f, line)

    @Synchronized
    fun offer(action: String?, button: String, x: Float, y: Float, dx: Float, dy: Float, line: String? = null): Boolean {
        val last = if (size > 0) entries[(head + size - 1) % entries.size] else null
        if (line == null && last != null && last.line == null && action == last.action) {
            if (action == "move" || action == null && abs(last.dx + dx) <= 10f && abs(last.dy + dy) <= 10f) {
                last.x = x
                last.y = y
                last.dx += dx
                last.dy += dy
                return true
            }
        }
        if (size == entries.size) return false
        val entry = entries[(head + size) % entries.size]
        entry.line = line
        entry.action = action
        entry.button = button
        entry.x = x
        entry.y = y
        entry.dx = dx
        entry.dy = dy
        size++
        if (size == 1) available.release()
        return true
    }

    suspend fun awaitInput() {
        runInterruptible {
            available.acquire()
            available.drainPermits()
        }
    }

    @Synchronized
    fun take(target: Entry): Boolean {
        if (size == 0) return false
        val entry = entries[head]
        target.line = entry.line
        target.action = entry.action
        target.button = entry.button
        target.x = entry.x
        target.y = entry.y
        target.dx = entry.dx
        target.dy = entry.dy
        entry.line = null
        head = (head + 1) % entries.size
        size--
        return true
    }
}
