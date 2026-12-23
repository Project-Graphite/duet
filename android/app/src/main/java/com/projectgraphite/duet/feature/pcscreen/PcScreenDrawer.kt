package com.projectgraphite.duet.feature.pcscreen

import androidx.annotation.StringRes
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.boundsInWindow
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.core.view.ViewCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Choice
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.ui.design.Chevron
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.Motion
import com.projectgraphite.duet.ui.design.Reveal
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.SlideFromStart
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusLine
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.forwardChevronDegrees
import com.projectgraphite.duet.ui.design.motion
import kotlinx.coroutines.delay
import kotlinx.serialization.json.JsonPrimitive
import kotlin.math.roundToInt

internal class PcDrawerActions(
    val close: () -> Unit,
    val setMode: (PcInputMode) -> Unit,
    val keyboard: () -> Unit,
    val fullKeyboard: (Boolean) -> Unit,
    val typing: (PcTyping) -> Unit,
    val frame: (Float) -> Unit,
    val display: (String) -> Unit,
    val showDisplay: (String, Boolean) -> Unit,
    val allDisplays: () -> Unit,
    val sound: (Boolean) -> Unit,
    val quality: (JsonPrimitive) -> Unit,
    val sas: () -> Unit,
    val disconnect: () -> Unit,
)

internal class PcDrawerData(
    val state: PcScreenStatus,
    val pcName: String?,
    val away: Boolean,
    @param:StringRes val limits: Int?,
    val mode: PcInputMode,
    val fullKeyboard: Boolean,
    val typing: PcTyping,
    val framing: PcFramingInfo,
    val qualityChoices: List<Choice>,
    val quality: JsonPrimitive?,
    val soundOn: Boolean,
    val busy: Boolean,
    val problem: UiText?,
)

@Composable
internal fun PcSessionDrawer(visible: Boolean, data: PcDrawerData, actions: PcDrawerActions, modifier: Modifier = Modifier) {
    val configuration = LocalConfiguration.current
    val landscape = configuration.screenWidthDp > configuration.screenHeightDp
    Box(modifier.fillMaxSize()) {
        AnimatedVisibility(visible, enter = fadeIn(motion(Motion.normal)), exit = fadeOut(motion(Motion.fast))) {
            Box(Modifier.fillMaxSize().background(Color(0x66000000)).clickable(remember { MutableInteractionSource() }, null, onClick = actions.close))
        }
        SlideFromStart(visible, Modifier.align(Alignment.CenterStart).safeDrawingPadding().padding(Space.s)) {
            Surface(
                Modifier.width(if (landscape) 280.dp else 264.dp),
                color = Duet.colors.surface,
                shape = Shapes.large,
                border = BorderStroke(1.dp, Duet.colors.outlineStrong),
            ) { DrawerContent(data, actions) }
        }
    }
}

@Composable
private fun DrawerContent(data: PcDrawerData, actions: PcDrawerActions) {
    val colors = Duet.colors
    val rows = pcDrawerRows(data.state.monitors.size, data.state.elevated, data.state.away, data.mode)
    var displayOpen by remember { mutableStateOf(false) }
    var qualityOpen by remember { mutableStateOf(false) }
    var typingOpen by remember { mutableStateOf(false) }
    var gesturesOpen by remember { mutableStateOf(false) }
    val shown = data.state.displays.map { it.id }
    val inputModeLabel = stringResource(R.string.pcscreen_input_mode)
    Column(Modifier.padding(horizontal = Space.s, vertical = Space.xs)) {
        Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
            Row(Modifier.fillMaxWidth().heightIn(min = 40.dp).padding(start = Space.s), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text(data.pcName ?: stringResource(R.string.pcscreen_pc), style = TypeScale.bodyStrong, color = colors.text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    StatusLine(stringResource(pcRouteLabel(data.away)), if (data.away) colors.warning else colors.positive)
                }
                IconAction(DuetIcons.close, stringResource(R.string.pcscreen_close_menu), tint = colors.textMuted, onClick = actions.close)
            }
            Divider()
            Column(Modifier.padding(horizontal = Space.s, vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                    Box(Modifier.weight(1f).semantics { contentDescription = inputModeLabel }) {
                        Segments(listOf(DuetIcons.cursor to stringResource(PcInputMode.Trackpad.label), DuetIcons.touch to stringResource(PcInputMode.Touch.label)), PcInputMode.entries.indexOf(data.mode), iconsOnly = true) { actions.setMode(PcInputMode.entries[it]) }
                    }
                    IconAction(DuetIcons.keyboard, stringResource(R.string.pcscreen_keyboard), enabled = data.state.showing, onClick = actions.keyboard)
                    pcFitRow(data.framing)?.let { row ->
                        IconAction(if (row.target == 1f) DuetIcons.fit else DuetIcons.resize, row.title.asString(), enabled = data.state.video != null) { actions.frame(row.target) }
                    }
                }
                Text(stringResource(pcModeHint(data.mode)).let { hint -> if (rows.keyboardShortcut) stringResource(R.string.pcscreen_with_keyboard_shortcut, hint) else hint }, style = TypeScale.caption, color = colors.textMuted)
            }
            Divider()
            if (rows.display) {
                DrawerRow(DuetIcons.monitor, stringResource(R.string.pcscreen_display), pcDisplaysValue(data.state.monitors, shown)?.asString(), enabled = !data.busy, chevron = if (displayOpen) 180f else 0f) { displayOpen = !displayOpen }
                Reveal(displayOpen) {
                    if (data.state.together) {
                        Column(Modifier.padding(start = Space.xxl)) {
                            if (shown.size > 1) DrawerRow(DuetIcons.fit, stringResource(R.string.pcscreen_fit_all_displays), null, enabled = data.state.video != null, onClick = actions.allDisplays)
                            for (item in data.state.monitors) {
                                DisplayRow(item, item.id in shown, shown.size > 1, !data.busy, { actions.display(item.id) }) { actions.showDisplay(item.id, it) }
                            }
                        }
                    } else {
                        Column(Modifier.padding(start = Space.xxl).selectableGroup()) {
                            for (item in data.state.monitors) {
                                MonitorRow(item, item.id in shown, !data.busy) { actions.display(item.id) }
                            }
                        }
                    }
                }
            }
            Reveal(data.problem != null) {
                Text(data.problem?.asString().orEmpty(), Modifier.padding(horizontal = Space.s, vertical = Space.xs).semantics { liveRegion = LiveRegionMode.Polite },
                    style = TypeScale.small, color = colors.warning)
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                DuetIcon(DuetIcons.speaker, null, Modifier.padding(start = Space.s), colors.textMuted, Size.iconSmall)
                Box(Modifier.weight(1f).padding(start = Space.m, end = Space.s)) {
                    ToggleRow(
                        title = stringResource(R.string.pcscreen_pc_sound),
                        detail = (if (data.state.audioBlocked) PC_AUDIO_ECHO_NOTE else data.state.audioLine)?.asString(),
                        checked = pcSoundSwitchOn(data.soundOn, data.state.audioBlocked, data.state.audioActive, data.state.showing),
                        enabled = !data.state.audioBlocked,
                        onChange = actions.sound,
                    )
                }
            }
            DrawerRow(DuetIcons.settings, stringResource(R.string.pcscreen_quality), data.qualityChoices.firstOrNull { it.value == data.quality }?.label, enabled = data.state.showing && !data.busy, chevron = if (qualityOpen) 180f else 0f) { qualityOpen = !qualityOpen }
            Reveal(qualityOpen) {
                Column(Modifier.padding(horizontal = Space.s, vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                    Segments(data.qualityChoices.map { null to it.label }, data.qualityChoices.indexOfFirst { it.value == data.quality }, enabled = data.state.showing && !data.busy) {
                        actions.quality(data.qualityChoices[it].value)
                    }
                    if (rows.awayLine) data.limits?.let { Text(stringResource(it), style = TypeScale.caption, color = colors.textMuted) }
                }
            }
            DrawerRow(DuetIcons.edit, stringResource(R.string.pcscreen_typing), pcTypingValue(data.fullKeyboard, data.typing).asString(), chevron = if (typingOpen) 180f else 0f) { typingOpen = !typingOpen }
            Reveal(typingOpen) {
                Column(Modifier.padding(horizontal = Space.s, vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                    Segments(listOf(DuetIcons.phone to stringResource(R.string.pcscreen_typing_phone), DuetIcons.keyboard to stringResource(R.string.pcscreen_typing_full)), if (data.fullKeyboard) 1 else 0) { actions.fullKeyboard(it == 1) }
                    Segments(PcTyping.entries.map { null to stringResource(it.label) }, data.typing.ordinal) { actions.typing(PcTyping.entries[it]) }
                    Text(stringResource(data.typing.hint), style = TypeScale.caption, color = colors.textMuted)
                }
            }
            Divider()
            if (rows.ctrlAltDel) DrawerRow(DuetIcons.shield, stringResource(R.string.pcscreen_send_sas), null, enabled = data.state.showing, onClick = actions.sas)
            DrawerRow(DuetIcons.info, stringResource(R.string.pcscreen_gestures), null, chevron = if (gesturesOpen) 180f else 0f) { gesturesOpen = !gesturesOpen }
            Reveal(gesturesOpen) {
                Column(Modifier.padding(horizontal = Space.s, vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                    GestureList(stringResource(PcInputMode.Trackpad.label), PC_GESTURES_TRACKPAD)
                    GestureList(stringResource(PcInputMode.Touch.label), PC_GESTURES_TOUCH)
                }
            }
        }
        Divider()
        DrawerRow(DuetIcons.power, stringResource(R.string.pcscreen_disconnect), null, danger = true, onClick = actions.disconnect)
    }
}

@Composable
private fun GestureList(title: String, gestures: List<Pair<Int, Int>>) {
    Text(title, style = TypeScale.label, color = Duet.colors.text)
    for ((gesture, result) in gestures) {
        Text(stringResource(R.string.pcscreen_gesture_result, stringResource(gesture), stringResource(result)), style = TypeScale.caption, color = Duet.colors.textMuted)
    }
}

@Composable
private fun Divider() {
    Box(Modifier.padding(vertical = Space.xs).fillMaxWidth().height(1.dp).background(Duet.colors.outline))
}

@Composable
private fun DrawerRow(icon: ImageVector, title: String, value: String?, enabled: Boolean = true, danger: Boolean = false, chevron: Float? = null, onClick: () -> Unit) {
    val colors = Duet.colors
    val ink = if (!enabled) colors.textFaint else if (danger) colors.danger else colors.text
    val stacked = LocalDensity.current.fontScale > 1.3f
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).clip(Shapes.small).clickable(enabled = enabled, role = Role.Button, onClick = onClick).padding(horizontal = Space.s),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        DuetIcon(icon, null, tint = if (danger || !enabled) ink else colors.textMuted, size = Size.iconSmall)
        Spacer(Modifier.width(Space.m))
        if (stacked) {
            Column(Modifier.weight(1f).padding(vertical = Space.xs)) {
                Text(title, style = TypeScale.bodyStrong, color = ink)
                value?.let { Text(it, style = TypeScale.caption, color = colors.textMuted) }
            }
        } else {
            Text(title, Modifier.weight(1f), style = TypeScale.bodyStrong, color = ink)
            value?.let {
                Spacer(Modifier.width(Space.s))
                Text(it, style = TypeScale.caption, color = colors.textMuted, maxLines = 2)
            }
        }
        chevron?.let { Chevron(it, Modifier.padding(start = Space.xs)) }
    }
}

@Composable
private fun MonitorRow(monitor: PcMonitor, current: Boolean, enabled: Boolean, onClick: () -> Unit) {
    val colors = Duet.colors
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).clip(Shapes.small)
            .selectable(current, enabled = enabled, role = Role.RadioButton, onClick = onClick).padding(horizontal = Space.s),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(monitor.name, style = TypeScale.body, color = if (enabled) colors.text else colors.textFaint)
            Text(pcMonitorDetail(monitor), style = TypeScale.caption, color = colors.textMuted)
        }
        if (current) DuetIcon(DuetIcons.check, null, tint = colors.text, size = Size.iconSmall)
    }
}

@Composable
private fun pcMonitorDetail(monitor: PcMonitor) = pcMonitorResolution(monitor).let { size ->
    if (pcMonitorPortrait(monitor)) stringResource(R.string.pcscreen_monitor_portrait, size) else size
}

@Composable
private fun DisplayRow(monitor: PcMonitor, shown: Boolean, canHide: Boolean, enabled: Boolean, onFocus: () -> Unit, onShow: (Boolean) -> Unit) {
    val colors = Duet.colors
    Row(Modifier.fillMaxWidth().heightIn(min = Size.touch), verticalAlignment = Alignment.CenterVertically) {
        Column(
            Modifier.weight(1f).clip(Shapes.small).clickable(enabled = enabled && shown, role = Role.Button, onClick = onFocus)
                .padding(horizontal = Space.s, vertical = Space.xs),
        ) {
            Text(monitor.name, style = TypeScale.body, color = if (enabled && shown) colors.text else colors.textFaint)
            Text(pcMonitorDetail(monitor), style = TypeScale.caption, color = colors.textMuted)
        }
        IconAction(
            if (shown) DuetIcons.eye else DuetIcons.eyeOff, stringResource(if (shown) R.string.pcscreen_hide_display else R.string.pcscreen_show_display, monitor.name),
            enabled = enabled && (!shown || canHide), tint = colors.textMuted,
        ) { onShow(!shown) }
    }
}

@Composable
private fun Segments(options: List<Pair<ImageVector?, String>>, selected: Int, enabled: Boolean = true, iconsOnly: Boolean = false, onPick: (Int) -> Unit) {
    val colors = Duet.colors
    val thumb = RoundedCornerShape(6.dp)
    Row(
        Modifier.fillMaxWidth().clip(Shapes.small).background(colors.surfaceRaised).padding(2.dp).selectableGroup(),
        horizontalArrangement = Arrangement.spacedBy(2.dp),
    ) {
        options.forEachIndexed { index, (icon, label) ->
            val chosen = index == selected
            val ink by animateColorAsState(if (chosen) colors.text else colors.textMuted, motion(Motion.fast), label = "ink")
            Row(
                Modifier
                    .weight(1f)
                    .heightIn(min = Size.touch)
                    .clip(thumb)
                    .then(if (chosen) Modifier.background(colors.background, thumb).border(1.dp, colors.outlineStrong, thumb) else Modifier)
                    .selectable(chosen, enabled = enabled, role = Role.RadioButton) { if (!chosen) onPick(index) }
                    .then(if (iconsOnly) Modifier.semantics { contentDescription = label } else Modifier)
                    .padding(horizontal = Space.xs),
                horizontalArrangement = Arrangement.Center,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                if (iconsOnly && icon != null) {
                    DuetIcon(icon, null, tint = ink, size = Size.iconSmall)
                    return@Row
                }
                icon?.takeIf { LocalDensity.current.fontScale <= 1.3f }?.let {
                    DuetIcon(it, null, tint = ink, size = 16.dp)
                    Spacer(Modifier.width(Space.xs))
                }
                Text(label, style = TypeScale.label, color = if (enabled) ink else colors.textFaint, maxLines = 1)
            }
        }
    }
}

@Composable
internal fun PcDrawerHandle(visible: Boolean, activity: Int, modifier: Modifier = Modifier, onOpen: () -> Unit) {
    var tick by remember { mutableFloatStateOf(0f) }
    var dimmed by remember { mutableStateOf(false) }
    LaunchedEffect(visible, activity, tick) {
        dimmed = false
        if (visible) {
            delay(3000)
            dimmed = true
        }
    }
    val alpha by animateFloatAsState(if (dimmed) 0.35f else 1f, motion(Motion.slow), label = "handle")
    val colors = Duet.colors
    val view = LocalView.current
    val openMenuLabel = stringResource(R.string.pcscreen_open_menu)
    DisposableEffect(view) { onDispose { ViewCompat.setSystemGestureExclusionRects(view, emptyList()) } }
    if (!visible) {
        LaunchedEffect(Unit) { ViewCompat.setSystemGestureExclusionRects(view, emptyList()) }
        return
    }
    val shape = RoundedCornerShape(topEnd = 12.dp, bottomEnd = 12.dp)
    BoxWithConstraints(modifier.fillMaxSize().safeDrawingPadding()) {
        val limit = with(LocalDensity.current) { ((maxHeight - 48.dp) / 2).toPx().coerceAtLeast(0f) }
        var offset by remember { mutableFloatStateOf(0f) }
        Box(
            Modifier
                .align(Alignment.CenterStart)
                .offset { IntOffset(0, offset.roundToInt()) }
                .size(48.dp)
                .onGloballyPositioned {
                    val bounds = it.boundsInWindow()
                    ViewCompat.setSystemGestureExclusionRects(view, listOf(android.graphics.Rect(bounds.left.roundToInt(), bounds.top.roundToInt(), bounds.right.roundToInt(), bounds.bottom.roundToInt())))
                }
                .clickable(interactionSource = null, indication = null, role = Role.Button) { tick++; onOpen() }
                .pointerInput(limit) {
                    detectVerticalDragGestures(onDragStart = { tick++ }) { change, drag ->
                        change.consume()
                        offset = (offset + drag).coerceIn(-limit, limit)
                    }
                }
                .graphicsLayer { this.alpha = alpha }
                .semantics { contentDescription = openMenuLabel },
            contentAlignment = Alignment.CenterStart,
        ) {
            Box(
                Modifier
                    .offset(x = (-1).dp)
                    .size(width = 25.dp, height = 48.dp)
                    .background(colors.surfaceOverlay.copy(alpha = 0.78f), shape)
                    .border(1.dp, colors.outlineStrong, shape),
                contentAlignment = Alignment.Center,
            ) { Chevron(forwardChevronDegrees(), Modifier.padding(start = Space.xs), size = 18.dp) }
        }
    }
}
