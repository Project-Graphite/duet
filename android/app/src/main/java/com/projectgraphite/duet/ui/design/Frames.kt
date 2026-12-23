package com.projectgraphite.duet.ui.design

import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R

@Composable
fun BrandMark(size: Dp = 28.dp) {
    val ink = Duet.colors.text
    val muted = Duet.colors.textMuted
    Canvas(Modifier.size(size)) {
        val scale = this.size.width / MARK_VIEWPORT
        val stroke = Stroke(width = MARK_STROKE * scale, join = StrokeJoin.Round)
        listOf(MARK_LEFT to muted, MARK_RIGHT to ink).forEach { (points, colour) ->
            val path = Path().apply {
                points.forEachIndexed { index, (x, y) -> if (index == 0) moveTo(x * scale, y * scale) else lineTo(x * scale, y * scale) }
                close()
            }
            drawPath(path, colour, style = stroke)
        }
    }
}

@Composable
fun TopBar(title: String?, back: (() -> Unit)?, progress: () -> Float, below: (@Composable () -> Unit)? = null, actions: (@Composable RowScope.() -> Unit)? = null) {
    val collapsed by remember { derivedStateOf { progress() >= 1f } }
    Column(Modifier.fillMaxWidth()) {
        Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).padding(horizontal = Space.xs), verticalAlignment = Alignment.CenterVertically) {
            if (back != null) IconAction(DuetIcons.back, stringResource(R.string.ui_back), mirrorInRtl = true, onClick = back) else Spacer(Modifier.width(Space.m))
            Box(Modifier.weight(1f).padding(horizontal = Space.xs)) {
                title?.let {
                    Text(
                        it,
                        style = TypeScale.headline,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.graphicsLayer { alpha = progress() }.then(if (collapsed) Modifier.semantics { heading() } else Modifier.clearAndSetSemantics { }),
                    )
                }
            }
            actions?.invoke(this)
        }
        below?.invoke()
        Box(Modifier.fillMaxWidth().height(1.dp).graphicsLayer { alpha = progress() }.background(Duet.colors.outline))
    }
}

@Composable
fun LargeTitle(title: String, modifier: Modifier = Modifier) {
    Text(title, style = TypeScale.display, maxLines = 3, overflow = TextOverflow.Ellipsis, modifier = modifier.padding(top = Space.xs, bottom = Space.s).semantics { heading() })
}

@Composable
fun PageScaffold(title: String?, back: (() -> Unit)?, header: (@Composable RowScope.() -> Unit)? = null, wide: Boolean = false, content: @Composable ColumnScope.() -> Unit) {
    val scroll = rememberScrollState()
    val threshold = with(LocalDensity.current) { COLLAPSE.roundToPx() }
    val progress = { (scroll.value / threshold.toFloat()).coerceIn(0f, 1f) }
    Box(Modifier.fillMaxSize().safeDrawingPadding(), contentAlignment = Alignment.TopCenter) {
        Column(Modifier.widthIn(max = if (wide) WIDE_MAX_WIDTH else MAX_WIDTH).fillMaxWidth()) {
            TopBar(title, back, progress, actions = header)
            Column(
                Modifier.fillMaxWidth().verticalScroll(scroll).padding(start = Space.l, end = Space.l, bottom = Space.xxl),
                verticalArrangement = Arrangement.spacedBy(Space.l),
            ) {
                title?.let { LargeTitle(it, Modifier.graphicsLayer { alpha = 1f - progress() }) }
                content()
            }
        }
    }
}

@Composable
fun ListScaffold(title: String?, back: (() -> Unit)?, actions: (@Composable RowScope.() -> Unit)? = null, state: LazyListState = rememberLazyListState(), content: LazyListScope.() -> Unit) {
    val threshold = with(LocalDensity.current) { COLLAPSE.roundToPx() }
    val progress = { if (state.firstVisibleItemIndex > 0) 1f else (state.firstVisibleItemScrollOffset / threshold.toFloat()).coerceIn(0f, 1f) }
    Box(Modifier.fillMaxSize().safeDrawingPadding(), contentAlignment = Alignment.TopCenter) {
        Column(Modifier.widthIn(max = MAX_WIDTH).fillMaxWidth()) {
            TopBar(title, back, progress, actions = actions)
            LazyColumn(
                Modifier.fillMaxWidth(),
                state = state,
                contentPadding = PaddingValues(start = Space.l, end = Space.l, bottom = Space.xxl),
                verticalArrangement = Arrangement.spacedBy(Space.s),
            ) {
                title?.let { item("title") { LargeTitle(it, Modifier.graphicsLayer { alpha = 1f - progress() }) } }
                content()
            }
        }
    }
}

@Composable
fun ListRow(icon: ImageVector?, title: String, detail: String?, modifier: Modifier = Modifier, onClick: (() -> Unit)? = null) {
    Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = modifier.fillMaxWidth().then(if (onClick == null) Modifier else Modifier.pressable(Shapes.large, onClick = onClick))) {
        Row(
            Modifier
                .fillMaxWidth()
                .heightIn(min = 64.dp)
                .padding(horizontal = Space.l, vertical = Space.m),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(Space.m),
        ) {
            icon?.let { Box(Modifier.size(40.dp).background(Duet.colors.surfaceRaised, CircleShape), contentAlignment = Alignment.Center) { DuetIcon(it, null, tint = Duet.colors.text, size = 20.dp) } }
            Column(Modifier.weight(1f)) {
                Text(title, style = TypeScale.bodyStrong, maxLines = 2, overflow = TextOverflow.Ellipsis)
                detail?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 2, overflow = TextOverflow.Ellipsis) }
            }
        }
    }
}

@Composable
fun EmptyState(icon: ImageVector, title: String, detail: String? = null, modifier: Modifier = Modifier, action: (@Composable () -> Unit)? = null) {
    Box(modifier.fillMaxWidth(), contentAlignment = Alignment.TopCenter) {
        Column(
            Modifier.widthIn(max = 320.dp).padding(vertical = Space.xxl, horizontal = Space.l),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(Space.xs),
        ) {
            Box(Modifier.size(44.dp).background(Duet.colors.surfaceRaised, CircleShape), contentAlignment = Alignment.Center) { DuetIcon(icon, null, tint = Duet.colors.textMuted, size = Size.iconSmall) }
            Spacer(Modifier.height(Space.xs))
            Text(title, style = TypeScale.bodyStrong, textAlign = TextAlign.Center)
            detail?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.Center) }
            action?.let {
                Spacer(Modifier.height(Space.s))
                it()
            }
        }
    }
}

@Composable
fun Skeleton(widths: List<Float>, modifier: Modifier = Modifier) {
    val pulse = if (Duet.reducedMotion) {
        remember { mutableFloatStateOf(PULSE_LOW) }
    } else {
        rememberInfiniteTransition(label = "skeleton").animateFloat(PULSE_LOW, 1f, infiniteRepeatable(tween(SKELETON_MILLIS), RepeatMode.Reverse), label = "pulse")
    }
    Column(modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        widths.forEach { fraction ->
            Box(Modifier.fillMaxWidth(fraction).height(14.dp).graphicsLayer { alpha = pulse.value }.background(Duet.colors.surfaceOverlay, Shapes.small))
        }
    }
}

private val MARK_LEFT = listOf(38.25f to 32f, 32f to 42.825f, 19.5f to 42.825f, 13.25f to 32f, 19.5f to 21.175f, 32f to 21.175f)
private val MARK_RIGHT = listOf(50.75f to 32f, 44.5f to 42.825f, 32f to 42.825f, 25.75f to 32f, 32f to 21.175f, 44.5f to 21.175f)
private const val MARK_VIEWPORT = 64f
private const val MARK_STROKE = 5f
private const val PULSE_LOW = 0.45f
private const val SKELETON_MILLIS = 900
private val COLLAPSE = 40.dp
private val MAX_WIDTH = 720.dp
