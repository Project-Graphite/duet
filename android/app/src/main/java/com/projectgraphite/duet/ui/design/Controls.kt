package com.projectgraphite.duet.ui.design

import androidx.compose.animation.Crossfade
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.animateFloatAsState

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.IntrinsicSize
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
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.layout
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.LayoutDirection
import com.projectgraphite.duet.R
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
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.offset
import androidx.compose.ui.window.Dialog
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Tone
import kotlin.math.roundToInt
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
        style == ButtonStyle.Secondary -> colors.surfaceRaised
        style == ButtonStyle.Danger -> colors.dangerSoft
        else -> Color.Transparent
    }
    val fill by animateColorAsState(background, motion(Motion.fast), label = "fill")
    val source = remember { MutableInteractionSource() }
    val content = when {
        !enabled -> colors.textFaint
        style == ButtonStyle.Danger -> colors.danger
        style == ButtonStyle.Quiet -> colors.textMuted
        else -> colors.text
    }
    Row(
        modifier
            .minimumInteractiveComponentSize()
            .defaultMinSize(minHeight = if (compact) 40.dp else Size.touch)
            .pressFeedback(source, null)
            .clip(Shapes.medium)
            .drawBehind { drawRect(fill) }
            .then(
                if (!enabled && style != ButtonStyle.Quiet) Modifier.border(1.dp, colors.outlineStrong, Shapes.medium)
                else if (style == ButtonStyle.Primary) Modifier.border(PRIMARY_BORDER, colors.accent, Shapes.medium)
                else Modifier,
            )
            .clickable(interactionSource = source, indication = ripple(color = content), enabled = enabled, role = Role.Button, onClick = onClick)
            .semantics { description?.let { contentDescription = it } }
            .padding(horizontal = if (compact) Space.m else Space.l, vertical = Space.s),
        horizontalArrangement = Arrangement.Center,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        icon?.let {
            DuetIcon(it, null, tint = content, size = Size.iconSmall)
            Spacer(Modifier.width(Space.s))
        }
        StatusText(label, (if (compact) TypeScale.label else TypeScale.bodyStrong).copy(textAlign = TextAlign.Center), content)
    }
}

@Composable
fun IconAction(icon: ImageVector, description: String, modifier: Modifier = Modifier, enabled: Boolean = true, tint: Color = Duet.colors.text, filled: Boolean = false, mirrorInRtl: Boolean = false, onClick: () -> Unit) {
    Box(
        modifier
            .size(Size.touch)
            .pressable(CircleShape, enabled, onClickLabel = description, onClick = onClick)
            .clip(CircleShape)
            .background(if (filled) Duet.colors.surfaceRaised else Color.Transparent)
            .semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) { DuetIcon(icon, null, tint = if (enabled) tint else Duet.colors.textFaint, mirrorInRtl = mirrorInRtl) }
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
        DuetButton(confirmed ?: action.label, style, action.unavailable == null, if (style == ButtonStyle.Primary) Modifier else Modifier.fillMaxWidth(), compact = compact, icon = if (confirmed != null) DuetIcons.check else null) {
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
fun forwardChevronDegrees() = if (LocalLayoutDirection.current == LayoutDirection.Rtl) 90f else -90f

@Composable
fun Chevron(degrees: Float, modifier: Modifier = Modifier, size: Dp = Size.iconSmall, color: Color = Duet.colors.textMuted) {
    val angle by animateFloatAsState(degrees, motion(), label = "chevron")
    DuetIcon(DuetIcons.chevron, null, modifier.graphicsLayer { rotationZ = angle }, color, size)
}

@Composable
fun NavRow(title: String, value: String?, badge: (@Composable () -> Unit)? = null, icon: ImageVector? = null, onClick: (() -> Unit)?) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).then(if (onClick == null) Modifier else Modifier.tapRow(Modifier.clickable(role = Role.Button, onClick = onClick))),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        icon?.let {
            DuetIcon(it, null, tint = Duet.colors.textMuted)
            Spacer(Modifier.width(Space.m))
        }
        Text(title, style = TypeScale.bodyStrong, modifier = Modifier.weight(1f))
        value?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Space.s)) }
        badge?.let {
            it()
            Spacer(Modifier.width(Space.s))
        }
        Chevron(forwardChevronDegrees())
    }
}

@Composable
fun ActionRow(title: String, icon: ImageVector? = null, danger: Boolean = false, enabled: Boolean = true, onClick: () -> Unit) {
    val tint = if (!enabled) Duet.colors.textFaint else if (danger) Duet.colors.danger else Duet.colors.text
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(enabled = enabled, role = Role.Button, onClick = onClick)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        icon?.let {
            DuetIcon(it, null, tint = if (danger || !enabled) tint else Duet.colors.textMuted)
            Spacer(Modifier.width(Space.m))
        }
        Text(title, style = TypeScale.bodyStrong, color = tint)
    }
}

@Composable
fun NavCard(title: String, value: String?, accent: Color? = null, badge: (@Composable () -> Unit)? = null, icon: ImageVector? = null, onClick: () -> Unit) {
    Surface(
        color = accent?.copy(alpha = ACCENT_FILL) ?: Duet.colors.surface,
        shape = Shapes.large,
        modifier = Modifier.fillMaxWidth().pressable(Shapes.large, onClick = onClick),
    ) {
        Box(Modifier.padding(horizontal = Space.l, vertical = Space.s)) { NavRow(title, value, badge, icon, null) }
    }
}

@Composable
fun ChoiceRow(title: String, options: List<String>, selected: Int, enabled: Boolean, detail: String? = null, allowed: List<Boolean>? = null, onPick: (Int) -> Unit) {
    val measurer = rememberTextMeasurer()
    BoxWithConstraints(Modifier.fillMaxWidth()) {
        val fits = with(LocalDensity.current) {
            segmented(
                options.map { measurer.measure(it, TypeScale.label, maxLines = 1, softWrap = false).size.width },
                (maxWidth - TRACK_INSET * 2).roundToPx(), TRACK_INSET.roundToPx(), Space.xs.roundToPx(),
            )
        }
        if (fits) Segments(title, detail, options, selected, enabled, allowed, maxWidth, onPick) else PickerRow(title, detail, options, selected, enabled, allowed, onPick)
    }
}

@Composable
private fun Segments(title: String, detail: String?, options: List<String>, selected: Int, enabled: Boolean, allowed: List<Boolean>?, width: Dp, onPick: (Int) -> Unit) {
    val colors = Duet.colors
    val slot = (width - TRACK_INSET * (options.size + 1)) / options.size
    val position by animateFloatAsState(selected.toFloat(), motion(), label = "segment")
    Column(Modifier.fillMaxWidth().padding(vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Column {
            Text(title, style = TypeScale.bodyStrong, color = if (enabled) colors.text else colors.textFaint)
            detail?.let { Text(it, style = TypeScale.small, color = colors.textMuted) }
        }
        Box(Modifier.fillMaxWidth().height(IntrinsicSize.Min).clip(Shapes.small).background(colors.surfaceRaised).padding(TRACK_INSET)) {
            if (selected >= 0) Box(
                Modifier
                    .offset { IntOffset(((slot + TRACK_INSET).toPx() * position).roundToInt(), 0) }
                    .width(slot)
                    .fillMaxHeight()
                    .graphicsLayer { alpha = if (enabled) 1f else DISABLED_FILL }
                    .background(colors.background, SEGMENT_SHAPE)
                    .border(1.dp, colors.outlineStrong, SEGMENT_SHAPE),
            )
            Row(Modifier.selectableGroup(), horizontalArrangement = Arrangement.spacedBy(TRACK_INSET)) {
                options.forEachIndexed { index, option ->
                    val chosen = index == selected
                    val itemEnabled = enabled && (allowed?.getOrNull(index) != false)
                    val ink by animateColorAsState(if (chosen) colors.text else colors.textMuted, motion(Motion.fast), label = "ink")
                    Box(
                        Modifier
                            .weight(1f)
                            .heightIn(min = 40.dp)
                            .clip(SEGMENT_SHAPE)
                            .selectable(chosen, enabled = itemEnabled, role = Role.RadioButton) { onPick(index) }
                            .padding(horizontal = Space.xs),
                        contentAlignment = Alignment.Center,
                    ) {
                        Text(option, style = TypeScale.label, maxLines = 1, color = if (itemEnabled || chosen) ink else colors.textFaint)
                    }
                }
            }
        }
    }
}

@Composable
private fun PickerRow(title: String, detail: String?, options: List<String>, selected: Int, enabled: Boolean, allowed: List<Boolean>?, onPick: (Int) -> Unit) {
    var open by remember { mutableStateOf(false) }
    val colors = Duet.colors
    Column(Modifier.fillMaxWidth().padding(vertical = Space.xs)) {
        Box(Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(enabled = enabled, role = Role.Button, onClickLabel = stringResource(R.string.ui_choose)) { open = true }), contentAlignment = Alignment.CenterStart) {
            Beside(Modifier.fillMaxWidth(), gap = Space.s, start = { Text(title, style = TypeScale.bodyStrong, color = if (enabled) Color.Unspecified else colors.textFaint) }) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    options.getOrNull(selected)?.let { Text(it, style = TypeScale.small, color = colors.textMuted) }
                    Chevron(0f, color = if (enabled) colors.textMuted else colors.textFaint)
                }
            }
        }
        detail?.let { Text(it, style = TypeScale.small, color = colors.textMuted) }
    }
    if (open) {
        Sheet(title, { open = false }) { close ->
            Column(Modifier.selectableGroup()) {
                options.forEachIndexed { index, option ->
                    val itemEnabled = enabled && (allowed?.getOrNull(index) != false)
                    RadioRow(option, index == selected, itemEnabled) {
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
fun RadioRow(label: String, chosen: Boolean, enabled: Boolean = true, detail: String? = null, onClick: () -> Unit) {
    val colors = Duet.colors
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.selectable(chosen, enabled = enabled, role = Role.RadioButton, onClick = onClick)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(20.dp).border(2.dp, if (!enabled) colors.textFaint else if (chosen) colors.accent else colors.outlineStrong, CircleShape), contentAlignment = Alignment.Center) {
            if (chosen) Box(Modifier.size(10.dp).background(if (enabled) colors.accent else colors.textFaint, CircleShape))
        }
        Spacer(Modifier.width(Space.l))
        Column(Modifier.weight(1f)) {
            Text(label, style = if (chosen) TypeScale.bodyStrong else TypeScale.body, color = if (enabled) Color.Unspecified else colors.textFaint)
            detail?.let { Text(it, style = TypeScale.caption, color = colors.textMuted, maxLines = 1, overflow = TextOverflow.StartEllipsis) }
        }
    }
}

@Composable
fun StatusLine(text: String, tone: Color, modifier: Modifier = Modifier) {
    val color by animateColorAsState(tone, motion(Motion.fast), label = "tone")
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(6.dp).background(color, CircleShape))
        Spacer(Modifier.width(Space.s))
        StatusText(text, TypeScale.label, color, maxLines = 1)
    }
}

@Composable
fun WarningCallout(modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    Surface(
        color = Duet.colors.warningSoft,
        shape = Shapes.large,
        border = BorderStroke(1.dp, Duet.colors.warning.copy(alpha = CALLOUT_BORDER)),
        modifier = modifier.fillMaxWidth(),
    ) {
        Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.s), content = content)
    }
}

@Composable
fun SectionTitle(title: String, description: String? = null) {
    Column(Modifier.padding(bottom = Space.s)) {
        Text(title, style = TypeScale.label, color = Duet.colors.textMuted, modifier = Modifier.semantics { heading() })
        if (description != null) Text(description, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(top = Space.xxs))
    }
}

@Composable
fun Card(modifier: Modifier = Modifier, accent: Color? = null, content: @Composable ColumnScope.() -> Unit) {
    Surface(
        color = accent?.copy(alpha = ACCENT_FILL) ?: Duet.colors.surface,
        shape = Shapes.large,
        border = accent?.let { BorderStroke(1.dp, it.copy(alpha = ACCENT_BORDER)) },
        modifier = modifier.fillMaxWidth().animatedSize(),
    ) {
        Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m), content = content)
    }
}

@Composable
fun CardRows(rows: List<@Composable () -> Unit>, plain: Boolean = false) {
    val inset = if (plain) 0.dp else Space.l
    Surface(color = if (plain) Color.Transparent else Duet.colors.surface, shape = Shapes.large, modifier = Modifier.fillMaxWidth()) {
        Column {
            rows.forEachIndexed { index, row ->
                if (index > 0) Box(Modifier.fillMaxWidth().padding(horizontal = inset).heightIn(min = 1.dp, max = 1.dp).background(Duet.colors.outline))
                Box(Modifier.fillMaxWidth().heightIn(min = ROW_MIN).padding(horizontal = inset, vertical = Space.xs), contentAlignment = Alignment.CenterStart) { row() }
            }
        }
    }
}

@Composable
fun Section(title: String, note: String? = null, rows: List<@Composable () -> Unit>, plain: Boolean = false) {
    Column {
        SectionTitle(title)
        CardRows(rows, plain)
        note?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(top = Space.s)) }
    }
}

@Composable
fun ToggleRow(title: String, detail: String?, checked: Boolean, enabled: Boolean = true, onChange: (Boolean) -> Unit) {
    val on = stringResource(R.string.ui_on)
    val off = stringResource(R.string.ui_off)
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = Size.touch)
            .tapRow(Modifier.toggleable(value = checked, enabled = enabled, role = Role.Switch, onValueChange = onChange))
            .semantics { stateDescription = if (checked) on else off },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f).padding(vertical = Space.xs).animatedSize()) {
            Text(title, style = TypeScale.bodyStrong, color = if (enabled) Duet.colors.text else Duet.colors.textFaint)
            Crossfade(detail, Modifier, motion(Motion.fast), label = "detail") { line -> line?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) } }
        }
        Spacer(Modifier.width(Space.m))
        DuetSwitch(checked, enabled)
    }
}

@Composable
private fun DuetSwitch(checked: Boolean, enabled: Boolean) {
    val colors = Duet.colors
    val lit = checked && enabled
    val track by animateColorAsState(if (lit) colors.accent else Color.Transparent, motion(Motion.fast), label = "track")
    val rim by animateColorAsState(if (lit) colors.accent else colors.textFaint, motion(Motion.fast), label = "rim")
    val thumb by animateColorAsState(if (lit) colors.onAccent else colors.textMuted, motion(Motion.fast), label = "thumb")
    val position by animateDpAsState(if (checked) 22.dp else 4.dp, motion(), label = "position")
    Box(
        Modifier
            .size(width = 44.dp, height = 26.dp)
            .graphicsLayer { alpha = if (enabled) 1f else DISABLED_FILL }
            .clip(CircleShape)
            .background(track)
            .border(2.dp, rim, CircleShape),
    ) {
        Box(Modifier.offset { IntOffset(position.roundToPx(), 4.dp.roundToPx()) }.size(18.dp).background(thumb, CircleShape))
    }
}

@Composable
fun Expandable(title: String, expanded: Boolean, onToggle: () -> Unit, style: TextStyle = TypeScale.bodyStrong, badge: (@Composable () -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    val expandedText = stringResource(R.string.ui_expanded)
    val collapsedText = stringResource(R.string.ui_collapsed)
    Column(Modifier.fillMaxWidth()) {
        Row(
            Modifier
                .fillMaxWidth()
                .heightIn(min = Size.touch)
                .tapRow(Modifier.clickable(role = Role.Button, onClick = onToggle))
                .semantics { stateDescription = if (expanded) expandedText else collapsedText },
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
        Reveal(expanded) {
            Column(Modifier.fillMaxWidth().padding(top = Space.s, bottom = Space.m), verticalArrangement = Arrangement.spacedBy(Space.m), content = content)
        }
    }
}

@Composable
fun NeedRow(title: String, why: String?, granted: Boolean, optional: Boolean, label: String, onClick: () -> Unit) {
    Beside(Modifier.fillMaxWidth(), start = {
        Column(Modifier.semantics(mergeDescendants = true) { }) {
            Text(title, style = TypeScale.bodyStrong)
            if (!granted && why != null) Text(if (optional) stringResource(R.string.ui_optional_why, why) else why, style = TypeScale.small, color = Duet.colors.textMuted)
        }
    }) {
        if (granted) StatusLine(stringResource(R.string.ui_on), Duet.colors.positive) else DuetButton(label, ButtonStyle.Secondary, true, compact = true, description = stringResource(R.string.ui_label_title, label, title), onClick = onClick)
    }
}

@Composable
fun WidgetFrame(title: String, icon: ImageVector, modifier: Modifier = Modifier, onOpen: (() -> Unit)?, content: @Composable ColumnScope.() -> Unit) {
    Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = modifier.fillMaxSize().then(if (onOpen == null) Modifier else Modifier.pressable(Shapes.large, onClick = onOpen)).animatedSize()) {
        Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                DuetIcon(icon, null, tint = Duet.colors.textMuted, size = Size.iconSmall)
                Spacer(Modifier.width(Space.s))
                Text(title, style = TypeScale.label, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f).semantics { heading() })
                if (onOpen != null) Chevron(forwardChevronDegrees(), size = 18.dp)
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
                    DuetButton(stringResource(R.string.ui_cancel), ButtonStyle.Secondary, true, Modifier.weight(1f), onClick = dismiss)
                    DuetButton(confirm, ButtonStyle.Danger, true, Modifier.weight(1f), onClick = accept)
                }
            }
        }
    }
}

const val CONFIRM_MILLIS = 1_600L
private val ROW_MIN = 56.dp
private val TRACK_INSET = 3.dp
private val SEGMENT_SHAPE = RoundedCornerShape(5.dp)
private val PRIMARY_BORDER = 1.5.dp
private const val MAX_SEGMENTS = 4
private const val ACCENT_FILL = 0.08f
private const val DISABLED_FILL = 0.4f
private const val ACCENT_BORDER = 0.30f
private const val CALLOUT_BORDER = 0.35f
