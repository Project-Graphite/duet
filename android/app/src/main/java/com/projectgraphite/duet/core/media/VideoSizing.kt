package com.projectgraphite.duet.core.media

import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

fun fitVideo(size: VideoSize, maxSize: Int, alignment: Int): VideoSize {
    val scale = min(1.0, maxSize.toDouble() / max(size.width, size.height))
    val step = max(2, alignment)
    return VideoSize(
        max(step, (size.width * scale).roundToInt() / step * step),
        max(step, (size.height * scale).roundToInt() / step * step),
    )
}
