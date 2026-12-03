package com.projectgraphite.duet.core.media

internal const val AUDIO_CLOCK_STALE_US = 500_000L

internal class AudioClock(private val nowNs: () -> Long = System::nanoTime) {
    private class Anchor(val ptsUs: Long, val nanoTime: Long)

    @Volatile private var anchor: Anchor? = null

    fun update(writtenEndPtsUs: Long, bufferedFrames: Int, sampleRate: Int) {
        val latencyUs = bufferedFrames.coerceAtLeast(0).toLong() * 1_000_000L / sampleRate
        anchor = Anchor(writtenEndPtsUs - latencyUs, nowNs())
    }

    fun reset() {
        anchor = null
    }

    fun positionUs(): Long? {
        val current = anchor ?: return null
        val elapsedUs = ((nowNs() - current.nanoTime) / 1_000L).coerceAtLeast(0L)
        if (elapsedUs > AUDIO_CLOCK_STALE_US) return null
        return current.ptsUs + elapsedUs
    }
}
