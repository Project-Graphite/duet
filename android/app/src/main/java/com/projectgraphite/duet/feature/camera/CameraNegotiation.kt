package com.projectgraphite.duet.feature.camera

import com.projectgraphite.duet.core.media.VideoSize
import kotlin.math.abs
import kotlin.math.ln

fun nearestSize(requested: VideoSize, sizes: List<VideoSize>): VideoSize {
    val aspect = requested.width.toDouble() / requested.height
    val area = requested.width.toDouble() * requested.height
    return sizes.minWith(
        compareBy<VideoSize>({ abs(it.width.toDouble() / it.height - aspect) > 0.01 }, { abs(ln(it.width.toDouble() * it.height / area)) })
    )
}

fun nearestFpsRange(fps: Int, ranges: List<IntRange>): IntRange = ranges.minWith(compareBy<IntRange>({ abs(it.last - fps) }, { -it.first }))

fun offeredRates(ranges: List<IntRange>, minFrameNanos: Long): List<Int> =
    listOf(30, 60).filter { rate -> ranges.any { it.last >= rate } && (minFrameNanos <= 0 || 1_000_000_000.0 / minFrameNanos >= rate - 0.5) }

fun lockedRotation(deviceRotation: Int, lock: String): Int = when (lock) {
    "landscape" -> if (deviceRotation % 180 == 90) deviceRotation else 90
    "portrait" -> if (deviceRotation % 180 == 0) deviceRotation else 0
    else -> deviceRotation
}
