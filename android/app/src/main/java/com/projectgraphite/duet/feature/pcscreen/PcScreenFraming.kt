package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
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

internal class PcLayout(val width: Int, val height: Int, val regions: List<PcRegion>, val home: PcRegion)

internal class PcDesk(val width: Int, val height: Int, val places: List<Pair<Int, Int>>)

internal fun pcDesk(monitors: List<PcMonitor>): PcDesk {
    val left = monitors.minOf { it.x }
    val top = monitors.minOf { it.y }
    if (monitors.distinctBy { it.x to it.y }.size < monitors.size) {
        val places = monitors.runningFold(0) { at, monitor -> at + monitor.width }
        return PcDesk(places.last(), monitors.maxOf { it.height }, places.dropLast(1).map { it to 0 })
    }
    return PcDesk(monitors.maxOf { it.x + it.width } - left, monitors.maxOf { it.y + it.height } - top, monitors.map { it.x - left to it.y - top })
}

internal fun pcLayout(monitors: List<PcMonitor>): PcLayout? {
    if (monitors.isEmpty()) return null
    val left = monitors.minOf { it.x }
    val top = monitors.minOf { it.y }
    val width = monitors.maxOf { it.x + it.width } - left
    val height = monitors.maxOf { it.y + it.height } - top
    val regions = monitors.map {
        PcRegion((it.x - left).toFloat() / width, (it.y - top).toFloat() / height, (it.x + it.width - left).toFloat() / width, (it.y + it.height - top).toFloat() / height)
    }
    return PcLayout(width, height, regions, regions[monitors.indexOfFirst { it.primary }.coerceAtLeast(0)])
}

internal fun pcShownMonitors(available: List<PcMonitor>, together: Boolean, wanted: List<String>): List<PcMonitor> {
    val chosen = available.filter { it.id in wanted }.sortedByDescending { it.primary }
    return when {
        chosen.size != wanted.distinct().size -> emptyList()
        together -> chosen.take(PC_MOST_DISPLAYS)
        else -> chosen.take(1)
    }
}

internal fun pcDefaultMonitors(available: List<PcMonitor>, together: Boolean, hidden: Set<String>): List<String> {
    val primary = available.firstOrNull { it.primary } ?: available.firstOrNull() ?: return emptyList()
    if (!together) return listOf(primary.id)
    return available.filter { it.id !in hidden }.ifEmpty { listOf(primary) }.take(PC_MOST_DISPLAYS).map { it.id }
}

internal fun pcStreamSide(preset: Int?, layout: PcLayout, monitors: List<PcMonitor>, most: Int): Int {
    val side = maxOf(layout.width, layout.height)
    return minOf(most, preset?.let { (it.toLong() * side / monitors.maxOf { monitor -> maxOf(monitor.width, monitor.height) }).toInt() } ?: most)
}

internal const val PC_MOST_DISPLAYS = 8

internal class PcFitRow(val title: UiText, val value: UiText, val target: Float)

internal fun pcFitRow(info: PcFramingInfo): PcFitRow? = when {
    info.zoom > 1.01f -> PcFitRow(UiText(R.string.pcscreen_fit_to_screen), UiText(R.string.pcscreen_percent, listOf((info.zoom * 100).roundToInt())), 1f)
    info.fillZoom > 1.02f -> PcFitRow(UiText(R.string.pcscreen_fill_view), UiText(R.string.pcscreen_fit), info.fillZoom)
    else -> null
}
