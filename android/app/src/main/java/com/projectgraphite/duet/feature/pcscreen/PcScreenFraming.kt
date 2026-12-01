package com.projectgraphite.duet.feature.pcscreen

import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

internal fun pcOrientationMismatch(viewWidth: Float, viewHeight: Float, fitWidth: Float, fitHeight: Float) =
    (viewHeight > viewWidth) != (fitHeight > fitWidth)

internal fun pcFillZoom(viewWidth: Float, viewHeight: Float, fitWidth: Float, fitHeight: Float): Float {
    if (fitWidth <= 0f || fitHeight <= 0f) return 1f
    val zoom = when {
        !pcOrientationMismatch(viewWidth, viewHeight, fitWidth, fitHeight) -> max(viewWidth / fitWidth, viewHeight / fitHeight)
        viewHeight > viewWidth -> min(2.2f, max(1.6f, viewHeight * 0.62f / fitHeight))
        else -> min(2f, viewWidth * 0.55f / fitWidth)
    }
    return zoom.coerceIn(1f, 5f)
}

internal fun pcDefaultZoom(viewWidth: Float, viewHeight: Float, fitWidth: Float, fitHeight: Float) =
    if (pcOrientationMismatch(viewWidth, viewHeight, fitWidth, fitHeight)) pcFillZoom(viewWidth, viewHeight, fitWidth, fitHeight) else 1f

internal data class PcFramingInfo(val zoom: Float = 1f, val fillZoom: Float = 1f)

internal class PcFitRow(val title: String, val value: String, val target: Float)

internal fun pcFitRow(info: PcFramingInfo): PcFitRow? = when {
    info.zoom > 1.01f -> PcFitRow("Fit to screen", "${(info.zoom * 100).roundToInt()}%", 1f)
    info.fillZoom > 1.02f -> PcFitRow("Fill view", "Fit", info.fillZoom)
    else -> null
}
