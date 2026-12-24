package com.projectgraphite.duet.ui.design

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

fun fitColumns(width: Dp, min: Dp, gap: Dp, max: Int = Int.MAX_VALUE): Int = ((width + gap) / (min + gap)).toInt().coerceIn(1, max)

fun balancedRowSize(count: Int, columns: Int): Int {
    val rows = ((count + columns - 1) / columns).coerceAtLeast(1)
    return ((count + rows - 1) / rows).coerceAtLeast(1)
}

@Composable
fun <T> EvenGrid(items: List<T>, min: Dp, gap: Dp, cell: @Composable (T, Modifier) -> Unit) {
    val fitted = min * LocalDensity.current.fontScale.coerceAtMost(MAX_SCALE)
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val rows = items.chunked(balancedRowSize(items.size, fitColumns(maxWidth, fitted, gap)))
        Column(verticalArrangement = Arrangement.spacedBy(gap)) {
            rows.forEach { row ->
                Row(Modifier.fillMaxWidth().height(IntrinsicSize.Max), horizontalArrangement = Arrangement.spacedBy(gap)) {
                    row.forEach { cell(it, Modifier.weight(1f).fillMaxHeight()) }
                }
            }
        }
    }
}

@Composable
fun TwoColumns(blocks: List<@Composable () -> Unit>) {
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        if (maxWidth < TWO_COLUMNS_FROM) {
            Column(verticalArrangement = Arrangement.spacedBy(Space.l)) { blocks.forEach { it() } }
        } else {
            Row(horizontalArrangement = Arrangement.spacedBy(Space.xl), verticalAlignment = Alignment.Top) {
                blocks.chunked((blocks.size + 1) / 2).forEach { half ->
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(Space.l)) { half.forEach { it() } }
                }
            }
        }
    }
}

@Composable
fun Beside(modifier: Modifier = Modifier, gap: Dp = Space.m, start: @Composable () -> Unit, end: @Composable () -> Unit) {
    Layout({ Box { start() }; Box { end() } }, modifier) { measurables, constraints ->
        val (first, last) = measurables
        val total = constraints.maxWidth
        val loose = Constraints(maxWidth = total)
        val startMin = first.minIntrinsicWidth(Constraints.Infinity)
        val endWidth = last.maxIntrinsicWidth(Constraints.Infinity)
        val gapPx = if (endWidth > 0) gap.roundToPx() else 0
        if (startMin + endWidth + gapPx <= total) {
            val endPlaceable = last.measure(Constraints(maxWidth = endWidth))
            val startPlaceable = first.measure(Constraints(maxWidth = total - endPlaceable.width - gapPx))
            val height = maxOf(startPlaceable.height, endPlaceable.height)
            layout(total, height) {
                startPlaceable.placeRelative(0, (height - startPlaceable.height) / 2)
                endPlaceable.placeRelative(total - endPlaceable.width, (height - endPlaceable.height) / 2)
            }
        } else {
            val startPlaceable = first.measure(loose)
            val endPlaceable = last.measure(loose)
            layout(total, startPlaceable.height + gapPx / 2 + endPlaceable.height) {
                startPlaceable.placeRelative(0, 0)
                endPlaceable.placeRelative(total - endPlaceable.width, startPlaceable.height + gapPx / 2)
            }
        }
    }
}

val WIDE_MAX_WIDTH = 1080.dp
private val TWO_COLUMNS_FROM = 640.dp
private const val MAX_SCALE = 1.6f
