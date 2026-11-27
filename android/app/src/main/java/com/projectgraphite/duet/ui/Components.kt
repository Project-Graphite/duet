package com.projectgraphite.duet.ui

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.minimumInteractiveComponentSize
import androidx.compose.material3.SheetValue
import androidx.compose.material3.rememberBottomSheetState
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.layout.layout
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.offset
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Tone
import kotlinx.coroutines.launch

enum class ButtonStyle { Primary, Secondary, Quiet, Danger }

fun Modifier.tapRow(action: Modifier): Modifier = layout { measurable, constraints ->
    val bleed = Graphite.Space2.roundToPx()
    val placeable = measurable.measure(constraints.offset(horizontal = bleed * 2))
    layout(placeable.width - bleed * 2, placeable.height) { placeable.place(-bleed, 0) }
}.clip(Graphite.FieldShape).then(action).padding(horizontal = Graphite.Space2)

fun segmented(labelWidths: List<Int>, available: Int, gap: Int, padding: Int): Boolean {
    if (labelWidths.size !in 2..MAX_SEGMENTS) return false
    val segment = (available - gap * (labelWidths.size - 1)) / labelWidths.size
    return labelWidths.all { it + padding * 2 <= segment }
}

@Composable
fun GraphiteButton(label: String, style: ButtonStyle, enabled: Boolean, modifier: Modifier = Modifier, compact: Boolean = false, description: String? = null, onClick: () -> Unit) {
    val background = when {
        style != ButtonStyle.Primary -> Color.Transparent
        enabled -> Graphite.Ink
        else -> Graphite.LineSoft
    }
    val content = when (style) {
        ButtonStyle.Primary -> if (enabled) Graphite.Paper else Graphite.Faint
        ButtonStyle.Secondary -> if (enabled) Graphite.Ink else Graphite.Faint
        ButtonStyle.Quiet -> if (enabled) Graphite.Muted else Graphite.Faint
        ButtonStyle.Danger -> Graphite.Danger
    }
    Box(
        modifier
            .minimumInteractiveComponentSize()
            .defaultMinSize(minHeight = if (compact) 40.dp else 48.dp)
            .clip(Graphite.FieldShape)
            .background(background)
            .then(if (style == ButtonStyle.Secondary || style == ButtonStyle.Danger || (style == ButtonStyle.Primary && !enabled)) Modifier.border(1.dp, Graphite.Line, Graphite.FieldShape) else Modifier)
            .clickable(interactionSource = null, indication = ripple(color = content), enabled = enabled, role = Role.Button, onClick = onClick)
            .semantics { description?.let { contentDescription = it } }
            .padding(horizontal = if (compact) Graphite.Space3 else Graphite.Space4, vertical = Graphite.Space2),
        contentAlignment = Alignment.Center,
    ) {
        Text(label, style = if (compact) Graphite.Small else Graphite.Body, color = content, fontWeight = if (style == ButtonStyle.Primary) FontWeight.SemiBold else FontWeight.Medium, textAlign = TextAlign.Center)
    }
}

val LocalConfirm = staticCompositionLocalOf<(String) -> Unit> { { } }

@Composable
fun ActionButton(action: HomeAction, style: ButtonStyle, modifier: Modifier = Modifier, compact: Boolean = false, showReason: Boolean = true) {
    val confirm = LocalConfirm.current
    Column(modifier) {
        GraphiteButton(action.label, style, action.unavailable == null, Modifier.fillMaxWidth(), compact = compact) {
            action.run()
            action.done?.let(confirm)
        }
        if (showReason) action.unavailable?.let { Text(it, style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(top = Graphite.Space1)) }
    }
}

fun toneColor(tone: Tone) = when (tone) {
    Tone.Calm -> Graphite.Muted
    Tone.Live -> Graphite.Live
    Tone.Waiting -> Graphite.Wip
    Tone.Trouble -> Graphite.Danger
}

@Composable
fun Chevron(degrees: Float, modifier: Modifier = Modifier, size: Dp = 20.dp, color: Color = Graphite.Muted) {
    val angle by animateFloatAsState(degrees, label = "chevron")
    Canvas(modifier.size(size).rotate(angle)) {
        val stroke = 1.75.dp.toPx()
        val half = this.size.width * 0.28f
        val middle = Offset(this.size.width / 2, this.size.height / 2 + half / 2)
        drawLine(color, Offset(middle.x - half, middle.y - half), middle, stroke, StrokeCap.Round)
        drawLine(color, Offset(middle.x + half, middle.y - half), middle, stroke, StrokeCap.Round)
    }
}

@Composable
fun NavRow(title: String, value: String?, badge: (@Composable () -> Unit)? = null, onClick: (() -> Unit)?) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = 48.dp).then(if (onClick == null) Modifier else Modifier.tapRow(Modifier.clickable(role = Role.Button, onClick = onClick))),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f))
        value?.let { Text(it, style = Graphite.Small, color = Graphite.Muted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Graphite.Space2)) }
        badge?.let {
            it()
            Spacer(Modifier.width(Graphite.Space2))
        }
        Chevron(-90f)
    }
}

@Composable
fun NavCard(title: String, value: String?, accent: Color? = null, badge: (@Composable () -> Unit)? = null, onClick: () -> Unit) {
    Surface(
        onClick = onClick,
        color = Graphite.Surface,
        shape = Graphite.CardShape,
        border = BorderStroke(1.dp, accent ?: Graphite.Line),
        modifier = Modifier.fillMaxWidth(),
    ) {
        Box(Modifier.padding(horizontal = Graphite.Space6, vertical = Graphite.Space3)) { NavRow(title, value, badge, null) }
    }
}

@Composable
fun ChoiceRow(title: String, options: List<String>, selected: Int, enabled: Boolean, onPick: (Int) -> Unit) {
    val measurer = rememberTextMeasurer()
    val label = Graphite.Small.copy(fontWeight = FontWeight.Medium)
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val fits = with(LocalDensity.current) {
            segmented(
                options.map { measurer.measure(it, label, maxLines = 1, softWrap = false).size.width },
                (maxWidth - TRACK_INSET * 2).roundToPx(), TRACK_INSET.roundToPx(), Graphite.Space2.roundToPx(),
            )
        }
        if (fits) Segments(title, options, selected, enabled, label, onPick) else PickerRow(title, options, selected, enabled, onPick)
    }
}

@Composable
private fun Segments(title: String, options: List<String>, selected: Int, enabled: Boolean, label: TextStyle, onPick: (Int) -> Unit) {
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
        Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, color = if (enabled) Graphite.Ink else Graphite.Faint)
        Row(
            Modifier
                .fillMaxWidth()
                .border(1.dp, Graphite.Line, Graphite.FieldShape)
                .padding(TRACK_INSET)
                .selectableGroup(),
            horizontalArrangement = Arrangement.spacedBy(TRACK_INSET),
        ) {
            options.forEachIndexed { index, option ->
                val chosen = index == selected
                val fill by animateColorAsState(if (chosen) Graphite.Ink else Color.Transparent, label = "segment")
                Box(
                    Modifier
                        .weight(1f)
                        .heightIn(min = 42.dp)
                        .clip(SEGMENT_SHAPE)
                        .background(fill)
                        .selectable(chosen, enabled = enabled, role = Role.RadioButton) { onPick(index) }
                        .padding(horizontal = Graphite.Space2),
                    contentAlignment = Alignment.Center,
                ) {
                    Text(option, style = label, maxLines = 1, color = when {
                        !enabled -> Graphite.Faint
                        chosen -> Graphite.Paper
                        else -> Graphite.Ink
                    })
                }
            }
        }
    }
}

@Composable
private fun PickerRow(title: String, options: List<String>, selected: Int, enabled: Boolean, onPick: (Int) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Row(
        Modifier.fillMaxWidth().heightIn(min = 48.dp).tapRow(Modifier.clickable(enabled = enabled, role = Role.Button, onClickLabel = "Choose") { open = true }),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, color = if (enabled) Graphite.Ink else Graphite.Faint, modifier = Modifier.weight(1f))
        options.getOrNull(selected)?.let { Text(it, style = Graphite.Small, color = Graphite.Muted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Graphite.Space2)) }
        Chevron(0f, color = if (enabled) Graphite.Muted else Graphite.Faint)
    }
    if (open) {
        Sheet(title, { open = false }) { close ->
            Column(Modifier.selectableGroup()) {
                options.forEachIndexed { index, option ->
                    RadioRow(option, index == selected) {
                        onPick(index)
                        close()
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun Sheet(title: String, dismiss: () -> Unit, content: @Composable ColumnScope.(close: () -> Unit) -> Unit) {
    val state = rememberBottomSheetState(SheetValue.Hidden, setOf(SheetValue.Hidden, SheetValue.Expanded))
    val scope = rememberCoroutineScope()
    val close: () -> Unit = { scope.launch { state.hide() }.invokeOnCompletion { dismiss() } }
    ModalBottomSheet(
        onDismissRequest = dismiss,
        sheetState = state,
        shape = RoundedCornerShape(topStart = 20.dp, topEnd = 20.dp),
        containerColor = Graphite.Surface,
        contentColor = Graphite.Ink,
        scrimColor = Color.Black.copy(alpha = 0.6f),
        dragHandle = { Box(Modifier.padding(vertical = Graphite.Space3).size(width = 36.dp, height = 4.dp).background(Graphite.Line, CircleShape)) },
    ) {
        Column(
            Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = Graphite.Space6, end = Graphite.Space6, bottom = Graphite.Space6),
            verticalArrangement = Arrangement.spacedBy(Graphite.Space1),
        ) {
            Text(title, style = Graphite.H2, modifier = Modifier.padding(bottom = Graphite.Space2).semantics { heading() })
            content(close)
        }
    }
}

@Composable
fun RadioRow(label: String, chosen: Boolean, onClick: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = 48.dp).tapRow(Modifier.selectable(chosen, role = Role.RadioButton, onClick = onClick)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(20.dp).border(2.dp, if (chosen) Graphite.Ink else Graphite.Muted, CircleShape), contentAlignment = Alignment.Center) {
            if (chosen) Box(Modifier.size(10.dp).background(Graphite.Ink, CircleShape))
        }
        Spacer(Modifier.width(Graphite.Space4))
        Text(label, style = Graphite.Body, fontWeight = if (chosen) FontWeight.Medium else FontWeight.Normal, modifier = Modifier.weight(1f))
    }
}

@Composable
fun StatusBadge(text: String, tone: Color) {
    Row(
        Modifier.heightIn(min = 24.dp).border(1.dp, tone.copy(alpha = 0.5f), CircleShape).padding(horizontal = Graphite.Space2, vertical = 2.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(6.dp).background(tone, CircleShape))
        Spacer(Modifier.width(6.dp))
        Text(text, style = Graphite.Micro, color = tone, maxLines = 1)
    }
}

@Composable
fun SectionTitle(title: String, description: String? = null) {
    Column(Modifier.padding(bottom = Graphite.Space3)) {
        Text(title, style = Graphite.H2, modifier = Modifier.semantics { heading() })
        if (description != null) Text(description, style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(top = Graphite.Space1))
    }
}

@Composable
fun Card(modifier: Modifier = Modifier, accent: Color? = null, content: @Composable ColumnScope.() -> Unit) {
    Surface(
        color = Graphite.Surface,
        shape = Graphite.CardShape,
        border = BorderStroke(1.dp, accent ?: Graphite.Line),
        modifier = modifier.fillMaxWidth(),
    ) {
        Column(Modifier.padding(Graphite.Space6), verticalArrangement = Arrangement.spacedBy(Graphite.Space3), content = content)
    }
}

@Composable
fun CardRows(rows: List<@Composable () -> Unit>) {
    Surface(color = Graphite.Surface, shape = Graphite.CardShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
        Column {
            rows.forEachIndexed { index, row ->
                if (index > 0) HorizontalDivider(color = Graphite.LineSoft, thickness = 1.dp)
                Box(Modifier.padding(horizontal = Graphite.Space6, vertical = Graphite.Space4)) { row() }
            }
        }
    }
}

@Composable
fun ItemRow(title: String, detail: String?, badge: (@Composable () -> Unit)? = null, trailing: (@Composable () -> Unit)? = null) {
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
        Column(Modifier.fillMaxWidth().semantics(mergeDescendants = true) { }, verticalArrangement = Arrangement.spacedBy(2.dp)) {
            TitleRow(title, Graphite.Body.copy(fontWeight = FontWeight.Medium), badge)
            if (detail != null) Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        trailing?.invoke()
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun TitleRow(title: String, style: TextStyle, badge: (@Composable () -> Unit)?, modifier: Modifier = Modifier) {
    FlowRow(
        modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalArrangement = Arrangement.spacedBy(Graphite.Space1),
        itemVerticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = style, modifier = Modifier.padding(end = Graphite.Space3))
        badge?.invoke()
    }
}

@Composable
fun ToggleRow(title: String, detail: String?, checked: Boolean, enabled: Boolean = true, onChange: (Boolean) -> Unit) {
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = 48.dp)
            .tapRow(Modifier.toggleable(value = checked, enabled = enabled, role = Role.Switch, onValueChange = onChange))
            .semantics { stateDescription = if (checked) "On" else "Off" },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f).padding(vertical = Graphite.Space1)) {
            Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, color = if (enabled) Graphite.Ink else Graphite.Faint)
            detail?.let { Text(it, style = Graphite.Small, color = Graphite.Muted) }
        }
        Spacer(Modifier.width(Graphite.Space3))
        GraphiteToggle(checked, enabled)
    }
}

@Composable
private fun GraphiteToggle(checked: Boolean, enabled: Boolean) {
    val track by animateColorAsState(if (checked) Graphite.Ink else Color.Transparent, label = "track")
    val thumb by animateColorAsState(if (checked) Graphite.Paper else Graphite.Muted, label = "thumb")
    val position by animateDpAsState(if (checked) 21.dp else 3.dp, label = "position")
    Box(
        Modifier
            .size(width = 40.dp, height = 22.dp)
            .clip(CircleShape)
            .background(track)
            .alpha(if (enabled) 1f else 0.4f)
            .border(1.dp, if (checked) Graphite.Ink else Graphite.Faint, CircleShape),
    ) {
        Box(Modifier.offset(x = position, y = 3.dp).size(16.dp).background(thumb, CircleShape))
    }
}

@Composable
fun Expandable(title: String, expanded: Boolean, onToggle: () -> Unit, style: TextStyle = Graphite.Body, badge: (@Composable () -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    Column(Modifier.fillMaxWidth()) {
        Row(
            Modifier
                .fillMaxWidth()
                .heightIn(min = 48.dp)
                .tapRow(Modifier.clickable(role = Role.Button, onClick = onToggle))
                .semantics { stateDescription = if (expanded) "Expanded" else "Collapsed" },
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(title, style = style, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f).semantics { heading() })
            badge?.let {
                Spacer(Modifier.width(Graphite.Space2))
                it()
                Spacer(Modifier.width(Graphite.Space2))
            }
            Chevron(if (expanded) 180f else 0f)
        }
        AnimatedVisibility(expanded, enter = expandVertically() + fadeIn(), exit = shrinkVertically() + fadeOut()) {
            Column(Modifier.fillMaxWidth().padding(top = Graphite.Space2, bottom = Graphite.Space3), verticalArrangement = Arrangement.spacedBy(Graphite.Space3), content = content)
        }
    }
}

@Composable
fun NeedRow(title: String, why: String, optional: Boolean, note: String?, label: String, onClick: () -> Unit) {
    ItemRow(title, why, badge = if (optional) { { StatusBadge("Optional", Graphite.Muted) } } else null) {
        note?.let { Text(it, style = Graphite.Small, color = Graphite.Ink) }
        GraphiteButton(label, ButtonStyle.Secondary, true, compact = true, description = "$label: $title", onClick = onClick)
    }
}

private val TRACK_INSET = 3.dp
private val SEGMENT_SHAPE = RoundedCornerShape(6.dp)
private const val MAX_SEGMENTS = 4
