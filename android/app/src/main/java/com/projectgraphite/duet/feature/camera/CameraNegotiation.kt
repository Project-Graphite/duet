package com.projectgraphite.duet.feature.camera

import kotlin.math.abs
import kotlin.math.ln

data class VideoSize(val width: Int, val height: Int)

fun nearestSize(requested: VideoSize, sizes: List<VideoSize>): VideoSize {
    val aspect = requested.width.toDouble() / requested.height
    val area = requested.width.toDouble() * requested.height
    return sizes.minWith(
        compareBy<VideoSize>({ abs(it.width.toDouble() / it.height - aspect) > 0.01 }, { abs(ln(it.width.toDouble() * it.height / area)) })
    )
}

fun nearestFpsRange(fps: Int, ranges: List<IntRange>): IntRange = ranges.minWith(compareBy<IntRange>({ abs(it.last - fps) }, { -it.first }))
