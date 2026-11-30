package com.projectgraphite.duet.core.media

internal const val AV_SYNC_TOLERANCE_US = 40_000L
internal const val AV_SYNC_MAX_DELAY_US = 100_000L
internal const val AV_SYNC_MAX_DRIFT_US = 2_000_000L
internal const val AUDIO_CLOCK_STALE_US = 500_000L

internal fun videoSyncDelayUs(videoPtsUs: Long, audioPtsUs: Long?): Long {
    if (audioPtsUs == null) return 0L
    val aheadUs = videoPtsUs - audioPtsUs
    if (aheadUs <= AV_SYNC_TOLERANCE_US || aheadUs > AV_SYNC_MAX_DRIFT_US) return 0L
    return (aheadUs - AV_SYNC_TOLERANCE_US).coerceAtMost(AV_SYNC_MAX_DELAY_US)
}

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

    fun delayForVideoUs(videoPtsUs: Long): Long = videoSyncDelayUs(videoPtsUs, positionUs())
}

internal const val AV_SYNC_MAX_PENDING_FRAMES = 3

internal class VideoSyncPacer(private val clock: AudioClock, private val nowNs: () -> Long = System::nanoTime) {
    private val pendingRenderNs = ArrayDeque<Long>()

    fun renderTimeNs(videoPtsUs: Long): Long? {
        val now = nowNs()
        while (pendingRenderNs.isNotEmpty() && pendingRenderNs.first() <= now) pendingRenderNs.removeFirst()
        val delayUs = clock.delayForVideoUs(videoPtsUs)
        if (delayUs <= 0L || pendingRenderNs.size >= AV_SYNC_MAX_PENDING_FRAMES) return null
        return (now + delayUs * 1_000L).also { pendingRenderNs.addLast(it) }
    }
}
