package com.projectgraphite.duet.feature.pcscreen

internal class PcScreenRetry(private val now: () -> Long) {
    private val started = now()
    private val deadline = started + 30_000L
    private var next = started + 2_000L

    fun remaining(): Long = (minOf(next, deadline) - now()).coerceAtLeast(0L)

    fun expired(): Boolean = now() >= deadline

    fun attemptDue(inFlight: Boolean): Boolean = !inFlight && !expired()

    fun attempted() {
        next = now() + 2_000L
    }
}
