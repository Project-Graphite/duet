package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.media.VideoSize
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

fun fitScreen(display: VideoSize, maxSize: Int, alignment: Int): VideoSize {
    val scale = min(1.0, maxSize.toDouble() / max(display.width, display.height))
    val step = max(2, alignment)
    return VideoSize(
        max(step, (display.width * scale).roundToInt() / step * step),
        max(step, (display.height * scale).roundToInt() / step * step),
    )
}
