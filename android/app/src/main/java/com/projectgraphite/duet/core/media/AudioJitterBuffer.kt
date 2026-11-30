package com.projectgraphite.duet.core.media

internal const val AUDIO_SAMPLE_RATE = 48_000
internal const val AUDIO_CHANNELS = 2
internal const val AUDIO_FRAME_BYTES = 4

internal data class AudioPull(val frames: Int, val endPtsUs: Long?, val silent: Boolean)

internal class AudioJitterBuffer(
    private val minTargetMs: Int,
    private val sampleRate: Int = AUDIO_SAMPLE_RATE,
) {
    private val framesPerMs = sampleRate / 1_000
    private val ringFrames = sampleRate / 2
    private val rampFrames = RAMP_MS * framesPerMs
    private val ring = ShortArray(ringFrames * AUDIO_CHANNELS)
    private var head = 0
    private var gainStep = 0
    private var lastLeft = 0
    private var lastRight = 0
    private var dropping = false
    private var hasPts = false
    private var tailPtsUs = 0L
    private var lastTargetChangeMs = Long.MIN_VALUE

    var targetMs: Int = minTargetMs
        private set
    var bufferedFrames: Int = 0
        private set
    var refilling: Boolean = true
        private set
    var underruns: Int = 0
        private set
    var droppedFrames: Long = 0L
        private set

    fun push(pcm: ByteArray, length: Int = pcm.size, ptsUs: Long, nowMs: Long) {
        if (length <= 0) return
        if (lastTargetChangeMs == Long.MIN_VALUE) lastTargetChangeMs = nowMs
        var frames = length / AUDIO_FRAME_BYTES
        if (frames == 0) return
        var offset = 0
        var startPtsUs = ptsUs
        if (frames > ringFrames) {
            val skip = frames - ringFrames
            offset = skip * AUDIO_FRAME_BYTES
            startPtsUs += skip.toLong() * 1_000_000L / sampleRate
            frames = ringFrames
        }
        if (bufferedFrames + frames > ringFrames) {
            discard(bufferedFrames + frames - ringFrames)
        }
        for (index in 0 until frames) {
            val base = offset + index * AUDIO_FRAME_BYTES
            val slot = (head + bufferedFrames + index) % ringFrames * AUDIO_CHANNELS
            ring[slot] = ((pcm[base].toInt() and 0xff) or (pcm[base + 1].toInt() shl 8)).toShort()
            ring[slot + 1] = ((pcm[base + 2].toInt() and 0xff) or (pcm[base + 3].toInt() shl 8)).toShort()
        }
        bufferedFrames += frames
        tailPtsUs = startPtsUs + frames.toLong() * 1_000_000L / sampleRate
        hasPts = true
    }

    fun pull(output: ShortArray, frameCount: Int, nowMs: Long, outputQueuedFrames: Int = 0): AudioPull {
        if (lastTargetChangeMs == Long.MIN_VALUE) lastTargetChangeMs = nowMs
        if (!refilling && targetMs > minTargetMs && nowMs - lastTargetChangeMs >= DECAY_INTERVAL_MS) {
            targetMs = (targetMs - DECAY_STEP_MS).coerceAtLeast(minTargetMs)
            lastTargetChangeMs = nowMs
        }
        if (refilling && bufferedFrames >= targetMs * framesPerMs) {
            refilling = false
        }
        if (!refilling && !dropping && bufferedFrames + outputQueuedFrames > (targetMs + OVERFLOW_MS) * framesPerMs) {
            dropping = true
        }
        var consumedReal = false
        for (frame in 0 until frameCount) {
            if (!refilling && bufferedFrames == 0) {
                refilling = true
                dropping = false
                underruns++
                targetMs = (targetMs + UNDERRUN_STEP_MS).coerceAtMost(MAX_TARGET_MS)
                lastTargetChangeMs = nowMs
            }
            if (refilling || dropping) {
                if (gainStep > 0) gainStep--
            } else if (gainStep < rampFrames) {
                gainStep++
            }
            if (!refilling) {
                val slot = head * AUDIO_CHANNELS
                lastLeft = ring[slot].toInt()
                lastRight = ring[slot + 1].toInt()
                head = (head + 1) % ringFrames
                bufferedFrames--
                consumedReal = true
            }
            if (dropping && gainStep == 0) {
                val excess = (bufferedFrames + outputQueuedFrames - targetMs * framesPerMs).coerceIn(0, bufferedFrames)
                if (excess > 0) discard(excess)
                dropping = false
            }
            val gain = gainStep.toDouble() / rampFrames
            output[frame * AUDIO_CHANNELS] = (lastLeft * gain).toInt().toShort()
            output[frame * AUDIO_CHANNELS + 1] = (lastRight * gain).toInt().toShort()
        }
        val endPts = if (consumedReal && hasPts) tailPtsUs - bufferedFrames.toLong() * 1_000_000L / sampleRate else null
        return AudioPull(frameCount, endPts, !consumedReal)
    }

    fun clear() {
        head = 0
        bufferedFrames = 0
        gainStep = 0
        lastLeft = 0
        lastRight = 0
        dropping = false
        refilling = true
        hasPts = false
    }

    private fun discard(frames: Int) {
        head = (head + frames) % ringFrames
        bufferedFrames -= frames
        droppedFrames += frames
    }

    companion object {
        const val WIFI_TARGET_MS = 30
        const val AWAY_TARGET_MS = 60
        const val MAX_TARGET_MS = 120
        const val OVERFLOW_MS = 60
        const val UNDERRUN_STEP_MS = 10
        const val DECAY_STEP_MS = 5
        const val DECAY_INTERVAL_MS = 5_000L
        const val RAMP_MS = 5
    }
}
