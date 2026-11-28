package com.projectgraphite.duet.ui.design

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.foundation.BorderStroke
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
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.SheetValue
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.minimumInteractiveComponentSize
import androidx.compose.material3.rememberBottomSheetState
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.layout
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.offset
import androidx.compose.ui.window.Dialog
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Tone
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

enum class ButtonStyle { Primary, Secondary, Quiet, Danger }

fun Modifier.tapRow(action: Modifier): Modifier = layout { measurable, constraints ->
    val bleed = Space.s.roundToPx()
    val placeable = measurable.measure(constraints.offset(horizontal = bleed * 2))
    layout(placeable.width - bleed * 2, placeable.height) { placeable.place(-bleed, 0) }
}.clip(Shapes.small).then(action).padding(horizontal = Space.s)

fun segmented(labelWidths: List<Int>, available: Int, gap: Int, padding: Int): Boolean {
    if (labelWidths.size !in 2..MAX_SEGMENTS) return false
    val segment = (available - gap * (labelWidths.size - 1)) / labelWidths.size
    return labelWidths.all { it + padding * 2 <= segment }
}

@Composable
fun DuetButton(
    label: String,
    style: ButtonStyle,
    enabled: Boolean,
    modifier: Modifier = Modifier,
    compact: Boolean = false,
    icon: ImageVector? = null,
    description: String? = null,
    onClick: () -> Unit,
) {
    val colors = Duet.colors
    val background = when {
        !enabled -> if (style == ButtonStyle.Quiet) Color.Transparent else colors.surfaceRaised
        style == ButtonStyle.Primary -> colors.accent
        style == ButtonStyle.Secondary -> colors.surfaceRaised
        style == ButtonStyle.Danger -> colors.danger.copy(alpha = 0.14f)
        else -> Color.Transparent
    }
    val content = when {
        !enabled -> colors.textFaint
        style == ButtonStyle.Primary -> colors.onAccent
        style == ButtonStyle.Danger -> colors.danger
        style == ButtonStyle.Quiet -> colors.accent
        else -> colors.text
    }
    Row(
        modifier
            .minimumInteractiveComponentSize()
            .defaultMinSize(minHeight = if (compact) 40.dp else Size.touch)
            .clip(Shapes.medium)
            .background(background)
            .clickable(interactionSource = null, indication = ripple(color = content), enabled = enabled, role = Role.Button, onClick = onClick)
            .semantics { description?.let { contentDescription = it } }
            .padding(horizontal = if (compact) Space.m else Space.l, vertical = Space.s),
        horizontalArrangement = Arrangement.Center,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        icon?.let {
            DuetIcon(it, tint = content, size = Size.iconSmall)
            Spacer(Modifier.width(Space.s))
        }
        Text(label, style = if (compact) TypeScale.label else TypeScale.bodyStrong, color = content, textAlign = TextAlign.Center)
    }
}

@Composable
fun IconAction(icon: ImageVector, description: String, modifier: Modifier = Modifier, enabled: Boolean = true, tint: Color = Duet.colors.text, filled: Boolean = false, onClick: () -> Unit) {
    Box(
        modifier
            .size(Size.touch)
            .clip(CircleShape)
            .background(if (filled) Duet.colors.surfaceRaised else Color.Transparent)
            .clickable(enabled = enabled, role = Role.Button, onClickLabel = description, onClick = onClick)
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) { DuetIcon(icon, tint = if (enabled) tint else Duet.colors.textFaint) }
}

val LocalConfirm = staticCompositionLocalOf<(String) -> Unit> { { } }

@Composable
fun ActionButton(action: HomeAction, style: ButtonStyle, modifier: Modifier = Modifier, compact: Boolean = false, showReason: Boolean = true) {
    var confirmed by remember { mutableStateOf<String?>(null) }
    LaunchedEffect(confirmed) {
        if (confirmed != null) {
            delay(CONFIRM_MILLIS)
            confirmed = null
        }
    }
    Column(modifier) {
        DuetButton(confirmed ?: action.label, style, action.unavailable == null, Modifier.fillMaxWidth(), compact = compact, icon = if (confirmed != null) DuetIcons.check else null) {
            if (confirmed == null) {
                action.run()
                confirmed = action.done
            }
        }
        if (showReason) action.unavailable?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(top = Space.xs)) }
    }
}

@Composable
fun toneColor(tone: Tone) = when (tone) {
    Tone.Calm -> Duet.colors.textMuted
    Tone.Live -> Duet.colors.positive
    Tone.Waiting -> Duet.colors.warning
    Tone.Trouble -> Duet.colors.danger
}

@Composable
fun Chevron(degrees: Float, modifier: Modifier = Modifier, size: Dp = Size.iconSmall, color: Color = Duet.colors.textMuted) {
    val angle by animateFloatAsState(degrees, tween(Motion.normal, easing = Motion.easing), label = "chevron")
    DuetIcon(DuetIcons.chevron, modifier.rotate(angle), color, size)
}

@Composable
fun NavRow(title: String, value: String?, badge: (@Composable () -> Unit)? = null, icon: ImageVector? = null, onClick: (() -> Unit)?) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).then(if (onClick == null) Modifier else Modifier.tapRow(Modifier.clickable(role = Role.Button, onClick = onClick))),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        icon?.let {
            DuetIcon(it, tint = Duet.colors.textMuted)
            Spacer(Modifier.width(Space.m))
        }
        Text(title, style = TypeScale.bodyStrong, modifier = Modifier.weight(1f))
        value?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Space.s)) }
        badge?.let {
            it()
            Spacer(Modifier.width(Space.s))
        }
        Chevron(-90f)
    }
}

@Composable
fun NavCard(title: String, value: String?, accent: Color? = null, badge: (@Composable () -> Unit)? = null, icon: ImageVector? = null, onClick: () -> Unit) {
    Surface(
        onClick = onClick,
        color = accent?.copy(alpha = 0.10f) ?: Duet.colors.surface,
        shape = Shapes.large,
        modifier = Modifier.fillMaxWidth(),
    ) {
        Box(Modifier.padding(horizontal = Space.l, vertical = Space.s)) { NavRow(title, value, badge, icon, null) }
    }
}

@Composable
fun ChoiceRow(title: String, options: List<String>, selected: Int, enabled: Boolean, onPick: (Int) -> Unit) {
    val measurer = rememberTextMeasurer()
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val fits = with(LocalDensity.current) {
            segmented(
                options.map { measurer.measure(it, TypeScale.label, maxLines = 1, softWrap = false).size.width },
                (maxWidth - TRACK_INSET * 2).roundToPx(), TRACK_INSET.roundToPx(), Space.s.roundToPx(),
            )
        }
        if (fits) Segments(title, options, selected, enabled, onPick) else PickerRow(title, options, selected, enabled, onPick)
    }
}

@Composable
private fun Segments(title: String, options: List<String>, selected: Int, enabled: Boolean, onPick: (Int) -> Unit) {
    val colors = Duet.colors
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Text(title, style = TypeScale.bodyStrong, color = if (enabled) colors.text else colors.textFaint)
        Row(
            Modifier.fillMaxWidth().clip(Shapes.medium).background(colors.surfaceRaised).padding(TRACK_INSET).selectableGroup(),
            horizontalArrangement = Arrangement.spacedBy(TRACK_INSET),
        ) {
            options.forEachIndexed { index, option ->
                val chosen = index == selected
                val fill by animateColorAsState(if (chosen) colors.surface else Color.Transparent, tween(Motion.fast), label = "segment")
                Box(
                    Modifier
                        .weight(1f)
                        .heightIn(min = 40.dp)
                        .clip(SEGMENT_SHAPE)
                        .background(fill)
                        .selectable(chosen, enabled = enabled, role = Role.RadioButton) { onPick(index) }
                        .padding(horizontal = Space.s),
                    contentAlignment = Alignment.Center,
                ) {
                    Text(option, style = TypeScale.label, maxLines = 1, color = when {
                        !enabled -> colors.textFaint
                        chosen -> colors.text
                        else -> colors.textMuted
                    })
                }
            }
        }
    }
}

@Composable
private fun PickerRow(title: String, options: List<String>, selected: Int, enabled: Boolean, onPick: (Int) -> Unit) {
    var open by remember { mutableStateOf(false) }
    val colors = Duet.colors
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(enabled = enabled, role = Role.Button, onClickLabel = "Choose") { open = true }),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = TypeScale.bodyStrong, color = if (enabled) colors.text else colors.textFaint, modifier = Modifier.weight(1f))
        options.getOrNull(selected)?.let { Text(it, style = TypeScale.small, color = colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Space.s)) }
        Chevron(0f, color = if (enabled) colors.textMuted else colors.textFaint)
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
        shape = Shapes.sheet,
        containerColor = Duet.colors.surface,
        contentColor = Duet.colors.text,
        scrimColor = Duet.colors.scrim,
        dragHandle = { Box(Modifier.padding(vertical = Space.m).size(width = 36.dp, height = 4.dp).background(Duet.colors.outlineStrong, CircleShape)) },
    ) {
        Column(
            Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).navigationBarsPadding().padding(start = Space.xl, end = Space.xl, bottom = Space.xl),
            verticalArrangement = Arrangement.spacedBy(Space.xs),
        ) {
            Text(title, style = TypeScale.headline, modifier = Modifier.padding(bottom = Space.s).semantics { heading() })
            content(close)
        }
    }
}

@Composable
fun RadioRow(label: String, chosen: Boolean, onClick: () -> Unit) {
    val colors = Duet.colors
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.selectable(chosen, role = Role.RadioButton, onClick = onClick)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(20.dp).border(2.dp, if (chosen) colors.accent else colors.outlineStrong, CircleShape), contentAlignment = Alignment.Center) {
            if (chosen) Box(Modifier.size(10.dp).background(colors.accent, CircleShape))
        }
        Spacer(Modifier.width(Space.l))
        Text(label, style = if (chosen) TypeScale.bodyStrong else TypeScale.body, modifier = Modifier.weight(1f))
    }
}

@Composable
fun StatusBadge(text: String, tone: Color) {
    Row(
        Modifier.heightIn(min = 24.dp).clip(CircleShape).background(tone.copy(alpha = 0.14f)).padding(horizontal = Space.s, vertical = Space.xxs),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(6.dp).background(tone, CircleShape))
        Spacer(Modifier.width(6.dp))
        Text(text, style = TypeScale.caption, color = tone, maxLines = 1)
    }
}

@Composable
fun SectionTitle(title: String, description: String? = null) {
    Column(Modifier.padding(start = Space.xs, bottom = Space.s)) {
        Text(title, style = TypeScale.label, color = Duet.colors.textMuted, modifier = Modifier.semantics { heading() })
        if (description != null) Text(description, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(top = Space.xxs))
    }
}

@Composable
fun Card(modifier: Modifier = Modifier, accent: Color? = null, content: @Composable ColumnScope.() -> Unit) {
    Surface(
        color = accent?.copy(alpha = 0.10f) ?: Duet.colors.surface,
        shape = Shapes.large,
        border = accent?.let { BorderStroke(1.dp, it.copy(alpha = 0.45f)) },
        modifier = modifier.fillMaxWidth(),
    ) {
        Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m), content = content)
    }
}

@Composable
fun CardRows(rows: List<@Composable () -> Unit>) {
    Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = Modifier.fillMaxWidth()) {
        Column {
            rows.forEachIndexed { index, row ->
                if (index > 0) Box(Modifier.fillMaxWidth().padding(horizontal = Space.l).heightIn(min = 1.dp, max = 1.dp).background(Duet.colors.outline))
                Box(Modifier.padding(horizontal = Space.l, vertical = Space.m)) { row() }
            }
        }
    }
}

@Composable
fun ItemRow(title: String, detail: String?, badge: (@Composable () -> Unit)? = null, trailing: (@Composable () -> Unit)? = null) {
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Column(Modifier.fillMaxWidth().semantics(mergeDescendants = true) { }, verticalArrangement = Arrangement.spacedBy(Space.xxs)) {
            TitleRow(title, TypeScale.bodyStrong, badge)
            if (detail != null) Text(detail, style = TypeScale.small, color = Duet.colors.textMuted)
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
        verticalArrangement = Arrangement.spacedBy(Space.xs),
        itemVerticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = style, modifier = Modifier.padding(end = Space.m))
        badge?.invoke()
    }
}

@Composable
fun ToggleRow(title: String, detail: String?, checked: Boolean, enabled: Boolean = true, onChange: (Boolean) -> Unit) {
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = Size.touch)
            .tapRow(Modifier.toggleable(value = checked, enabled = enabled, role = Role.Switch, onValueChange = onChange))
            .semantics { stateDescription = if (checked) "On" else "Off" },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f).padding(vertical = Space.xs)) {
            Text(title, style = TypeScale.bodyStrong, color = if (enabled) Duet.colors.text else Duet.colors.textFaint)
            detail?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) }
        }
        Spacer(Modifier.width(Space.m))
        DuetSwitch(checked, enabled)
    }
}

@Composable
private fun DuetSwitch(checked: Boolean, enabled: Boolean) {
    val colors = Duet.colors
    val track by animateColorAsState(if (checked) colors.accent else colors.surfaceOverlay, tween(Motion.fast), label = "track")
    val thumb by animateColorAsState(if (checked) colors.onAccent else colors.textMuted, tween(Motion.fast), label = "thumb")
    val position by animateDpAsState(if (checked) 22.dp else 4.dp, tween(Motion.normal, easing = Motion.easing), label = "position")
    Box(
        Modifier
            .size(width = 44.dp, height = 26.dp)
            .clip(CircleShape)
            .background(if (enabled) track else track.copy(alpha = 0.4f)),
    ) {
        Box(Modifier.offset(x = position, y = 4.dp).size(18.dp).background(thumb, CircleShape))
    }
}

@Composable
fun Expandable(title: String, expanded: Boolean, onToggle: () -> Unit, style: TextStyle = TypeScale.bodyStrong, badge: (@Composable () -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    Column(Modifier.fillMaxWidth()) {
        Row(
            Modifier
                .fillMaxWidth()
                .heightIn(min = Size.touch)
                .tapRow(Modifier.clickable(role = Role.Button, onClick = onToggle))
                .semantics { stateDescription = if (expanded) "Expanded" else "Collapsed" },
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(title, style = style, modifier = Modifier.weight(1f).semantics { heading() })
            badge?.let {
                Spacer(Modifier.width(Space.s))
                it()
                Spacer(Modifier.width(Space.s))
            }
            Chevron(if (expanded) 180f else 0f)
        }
        AnimatedVisibility(expanded, enter = expandVertically(tween(Motion.normal)) + fadeIn(tween(Motion.normal)), exit = shrinkVertically(tween(Motion.fast)) + fadeOut(tween(Motion.fast))) {
            Column(Modifier.fillMaxWidth().padding(top = Space.s, bottom = Space.m), verticalArrangement = Arrangement.spacedBy(Space.m), content = content)
        }
    }
}

@Composable
fun NeedRow(title: String, why: String, optional: Boolean, note: String?, label: String, onClick: () -> Unit) {
    ItemRow(title, why, badge = if (optional) { { StatusBadge("Optional", Duet.colors.textMuted) } } else null) {
        note?.let { Text(it, style = TypeScale.small) }
        DuetButton(label, ButtonStyle.Secondary, true, compact = true, description = "$label: $title", onClick = onClick)
    }
}

@Composable
fun WidgetFrame(title: String, icon: ImageVector, modifier: Modifier = Modifier, onOpen: (() -> Unit)?, content: @Composable ColumnScope.() -> Unit) {
    Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = modifier.fillMaxWidth().clip(Shapes.large).then(if (onOpen == null) Modifier else Modifier.clickable(role = Role.Button, onClick = onOpen))) {
        Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                DuetIcon(icon, tint = Duet.colors.textMuted, size = Size.iconSmall)
                Spacer(Modifier.width(Space.s))
                Text(title, style = TypeScale.label, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f).semantics { heading() })
                if (onOpen != null) Chevron(-90f, size = 18.dp)
            }
            content()
        }
    }
}

@Composable
fun ConfirmDialog(title: String, detail: String, confirm: String, dismiss: () -> Unit, accept: () -> Unit) {
    Dialog(onDismissRequest = dismiss) {
        Surface(color = Duet.colors.surface, shape = Shapes.large) {
            Column(Modifier.padding(Space.xl), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                Text(title, style = TypeScale.headline)
                Text(detail, style = TypeScale.small, color = Duet.colors.textMuted)
                Row(Modifier.padding(top = Space.s), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                    DuetButton("Cancel", ButtonStyle.Secondary, true, Modifier.weight(1f), onClick = dismiss)
                    DuetButton(confirm, ButtonStyle.Primary, true, Modifier.weight(1f), onClick = accept)
                }
            }
        }
    }
}

const val CONFIRM_MILLIS = 1_600L
private val TRACK_INSET = 3.dp
private val SEGMENT_SHAPE = RoundedCornerShape(10.dp)
private const val MAX_SEGMENTS = 4
