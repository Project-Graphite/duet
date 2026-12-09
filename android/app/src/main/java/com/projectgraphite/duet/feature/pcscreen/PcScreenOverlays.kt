package com.projectgraphite.duet.feature.pcscreen

import androidx.annotation.StringRes
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Appear
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TypeScale
import kotlinx.coroutines.delay

@Composable
internal fun PcPreSessionPanel(card: PcPreSessionCard, monitors: List<PcMonitor>, selected: String?, onCancel: () -> Unit, onClose: () -> Unit, onRetry: (String?) -> Unit) {
    val colors = Duet.colors
    Box(Modifier.fillMaxSize().background(colors.background).safeDrawingPadding(), contentAlignment = Alignment.Center) {
        Column(
            Modifier
                .widthIn(max = 320.dp)
                .fillMaxWidth()
                .padding(horizontal = Space.l)
                .clip(Shapes.large)
                .background(colors.surface)
                .border(1.dp, colors.outline, Shapes.large)
                .verticalScroll(rememberScrollState())
                .padding(Space.xl),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(Space.m),
        ) {
            Box(Modifier.size(44.dp).background(colors.surfaceRaised, CircleShape), contentAlignment = Alignment.Center) {
                DuetIcon(
                    when (card.icon) {
                        PcCardIcon.Monitor -> DuetIcons.monitor
                        PcCardIcon.Lock -> DuetIcons.lock
                    },
                    null,
                    tint = if (card.warning) colors.warning else colors.textMuted,
                )
            }
            StatusText(card.title.asString(), TypeScale.headline.copy(textAlign = TextAlign.Center), colors.text, Modifier.semantics { liveRegion = LiveRegionMode.Polite })
            card.detail?.let { Text(it.asString(), style = TypeScale.small, color = colors.textMuted, textAlign = TextAlign.Center) }
            if (card.busy) LinearProgressIndicator(Modifier.fillMaxWidth().height(3.dp), color = colors.accent, trackColor = colors.surfaceOverlay)
            val display = monitors.firstOrNull { it.id == selected } ?: monitors.firstOrNull { it.primary } ?: monitors.firstOrNull()
            if (card.canRetry && monitors.size > 1) {
                var expanded by remember { mutableStateOf(false) }
                Box {
                    TextButton(onClick = { expanded = true }) {
                        Text(display?.name.orEmpty())
                        DuetIcon(DuetIcons.chevron, null, Modifier.padding(start = Space.xs), size = Size.iconSmall)
                    }
                    DropdownMenu(expanded, onDismissRequest = { expanded = false }) {
                        monitors.forEach { monitor ->
                            DropdownMenuItem(
                                text = {
                                    Column {
                                        Text(monitor.name)
                                        Text(pcMonitorResolution(monitor), style = TypeScale.caption, color = colors.textMuted)
                                    }
                                },
                                trailingIcon = if (monitor == display) ({ DuetIcon(DuetIcons.check, null, size = Size.iconSmall) }) else null,
                                onClick = {
                                    expanded = false
                                    onRetry(monitor.id)
                                },
                            )
                        }
                    }
                }
            }
            when {
                card.busy -> DuetButton(stringResource(R.string.pcscreen_cancel), ButtonStyle.Secondary, true, onClick = onCancel)
                else -> Row(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                    DuetButton(stringResource(R.string.pcscreen_close), ButtonStyle.Secondary, true, onClick = onClose)
                    if (card.canRetry) DuetButton(card.retryLabel.asString(), ButtonStyle.Primary, true) { onRetry(display?.id) }
                }
            }
        }
    }
}

@Composable
internal fun PcStreamTransition(active: Boolean, line: UiText?, reconnecting: Boolean, onDisconnect: () -> Unit) {
    val colors = Duet.colors
    var visible by remember { mutableStateOf(false) }
    LaunchedEffect(active, reconnecting) {
        if (active && !reconnecting) delay(200)
        visible = active
    }
    var label by remember { mutableStateOf<UiText?>(line) }
    if (active && line != null) label = line
    Appear(active && (visible || reconnecting)) {
        Box(Modifier.fillMaxSize().background(if (reconnecting) Color(0xB3000000) else Color.Transparent).safeDrawingPadding(), contentAlignment = Alignment.TopCenter) {
            Row(
                Modifier
                    .padding(top = Space.m)
                    .background(colors.surfaceOverlay, CircleShape)
                    .border(1.dp, colors.outlineStrong, CircleShape)
                    .padding(start = Space.l, end = Space.xs),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(Space.s),
            ) {
                Box(Modifier.size(6.dp).background(colors.warning, CircleShape))
                Text(label?.asString().orEmpty(), style = TypeScale.label, color = colors.text)
                Box(
                    Modifier.heightIn(min = 40.dp).clip(CircleShape).clickable(role = Role.Button, onClick = onDisconnect).padding(horizontal = Space.m),
                    contentAlignment = Alignment.Center,
                ) { Text(stringResource(R.string.pcscreen_disconnect), style = TypeScale.label, color = colors.danger) }
            }
        }
    }
}

@Composable
internal fun PcGestureHint(@StringRes text: Int?, onDismiss: () -> Unit) {
    val colors = Duet.colors
    var shown by remember { mutableStateOf<Int?>(text) }
    if (text != null) shown = text
    LaunchedEffect(text) {
        if (text != null) {
            delay(6000)
            onDismiss()
        }
    }
    Appear(text != null) {
        Box(Modifier.fillMaxSize().safeDrawingPadding().padding(bottom = 20.dp), contentAlignment = Alignment.BottomCenter) {
            Row(
                Modifier
                    .widthIn(max = 340.dp)
                    .padding(horizontal = Space.l)
                    .background(colors.surfaceOverlay.copy(alpha = 0.92f), Shapes.large)
                    .border(BorderStroke(1.dp, colors.outlineStrong), Shapes.large)
                    .padding(horizontal = Space.l, vertical = Space.m),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(Space.m),
            ) {
                Text(shown?.let { stringResource(it) }.orEmpty(), Modifier.weight(1f, fill = false), style = TypeScale.small, color = colors.text)
                Box(Modifier.heightIn(min = 40.dp).clip(Shapes.small).clickable(role = Role.Button, onClick = onDismiss).padding(horizontal = Space.xs), contentAlignment = Alignment.Center) {
                    Text(stringResource(R.string.pcscreen_got_it), style = TypeScale.label, color = colors.text)
                }
            }
        }
    }
}

@Composable
internal fun PcKeyStrip(
    states: Map<String, PcModifierState>,
    elevated: Boolean,
    onKey: (String) -> Unit,
    onSas: () -> Unit,
    onSwap: () -> Unit,
    onDismiss: () -> Unit,
) {
    val colors = Duet.colors
    val scroll = rememberScrollState()
    Column(Modifier.background(colors.surface).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal))) {
        Box(Modifier.fillMaxWidth().height(1.dp).background(colors.outlineStrong))
        Row(Modifier.fillMaxWidth().height(44.dp)) {
            Box(Modifier.weight(1f).fillMaxHeight()) {
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                    Row(
                        Modifier.fillMaxSize().horizontalScroll(scroll).padding(horizontal = Space.s),
                        horizontalArrangement = Arrangement.spacedBy(Space.xs),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        PC_STRIP_GROUPS.forEachIndexed { index, group ->
                            if (index > 0) Spacer(Modifier.width(2.dp))
                            for (key in group) Keycap(key.label, states[key.name], key.name in PC_MODIFIER_KEYS) { onKey(key.name) }
                            if (index == 2 && elevated) Keycap("Ctrl+Alt+Del", null, false, onSas)
                        }
                    }
                    if (scroll.canScrollBackward) Fade(Modifier.align(Alignment.CenterStart), colors.surface, false)
                    if (scroll.canScrollForward) Fade(Modifier.align(Alignment.CenterEnd), colors.surface, true)
                }
            }
            Box(Modifier.width(1.dp).fillMaxHeight().padding(vertical = Space.s).background(colors.outline))
            PcBarButton(DuetIcons.keyboard, stringResource(R.string.pcscreen_full_keyboard), onSwap)
            PcBarButton(DuetIcons.chevron, stringResource(R.string.pcscreen_hide_keyboard), onDismiss)
        }
    }
}

@Composable
internal fun PcBarButton(icon: ImageVector, description: String, onClick: () -> Unit) {
    Box(
        Modifier.size(44.dp).clickable(role = Role.Button, onClick = onClick).semantics { contentDescription = description },
        contentAlignment = Alignment.Center,
    ) { DuetIcon(icon, null, tint = Duet.colors.textMuted) }
}

@Composable
private fun Fade(modifier: Modifier, color: Color, end: Boolean) {
    Box(
        modifier.width(24.dp).fillMaxHeight().background(
            Brush.horizontalGradient(if (end) listOf(Color.Transparent, color) else listOf(color, Color.Transparent)),
        ),
    )
}

@Composable
private fun Keycap(label: String, state: PcModifierState?, modifierKey: Boolean, onClick: () -> Unit) {
    val colors = Duet.colors
    val locked = state == PcModifierState.Locked
    val armed = state == PcModifierState.Armed
    val stateText = stringResource(if (locked) R.string.pcscreen_key_locked else if (armed) R.string.pcscreen_key_armed else R.string.pcscreen_key_off)
    val arrow = ARROW_KEYS[label]
    val arrowText = arrow?.let { stringResource(it.second) }
    Box(
        Modifier
            .heightIn(min = 32.dp)
            .widthIn(min = 38.dp)
            .clip(Shapes.small)
            .background(if (locked) colors.accent else if (armed) colors.accentSoft else colors.surfaceRaised)
            .border(if (armed) 1.5.dp else 1.dp, if (armed) colors.accent else colors.outlineStrong, Shapes.small)
            .clickable(role = Role.Button, onClick = onClick)
            .semantics {
                if (modifierKey) stateDescription = stateText
            }
            .padding(horizontal = 10.dp),
        contentAlignment = Alignment.Center,
    ) {
        val ink = if (locked) colors.onAccent else colors.text
        if (arrow != null) DuetIcon(DuetIcons.arrowUp, arrowText, Modifier.rotate(arrow.first), ink)
        else Text(label, style = TypeScale.label, color = ink, maxLines = 1)
        if (armed) Box(Modifier.align(Alignment.TopEnd).padding(top = 0.dp).size(4.dp).background(colors.accent, CircleShape))
        if (locked) Box(Modifier.align(Alignment.BottomCenter).size(width = 12.dp, height = 2.dp).background(colors.onAccent))
    }
}

internal val ARROW_KEYS = mapOf(
    "←" to (-90f to R.string.pcscreen_arrow_left),
    "↑" to (0f to R.string.pcscreen_arrow_up),
    "↓" to (180f to R.string.pcscreen_arrow_down),
    "→" to (90f to R.string.pcscreen_arrow_right),
)
