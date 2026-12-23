package com.projectgraphite.duet.feature.pcscreen

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.absoluteOffset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.times
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.pressable
import com.projectgraphite.duet.ui.design.toneColor

@Composable
internal fun PcDisplaysCard(feature: PcScreenFeature, card: FeatureCard, locked: Boolean, settings: @Composable () -> Unit) {
    val view by feature.state.collectAsState()
    var tuning by rememberSaveable { mutableStateOf(false) }
    val action = card.actions.first()
    val monitors = view.monitors.takeIf { action.unavailable == null }.orEmpty()
    Card {
        if (monitors.isNotEmpty()) Displays(monitors, view.displays.map { it.id }.toSet(), locked) { feature.open(it.id) }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
            if (monitors.isEmpty()) DuetIcon(DuetIcons.monitor, null, tint = Duet.colors.textMuted)
            Column(Modifier.weight(1f)) {
                Text(card.title, style = TypeScale.headline)
                StatusText(
                    action.unavailable ?: card.detail ?: if (view.requested) card.state else stringResource(if (monitors.size > 1) R.string.pcscreen_tap_display else R.string.pcscreen_see_and_control),
                    TypeScale.small,
                    if (view.requested) toneColor(card.tone) else Duet.colors.textMuted,
                )
            }
            if (action.unavailable == null) {
                IconAction(DuetIcons.settings, stringResource(R.string.ui_pc_stream_settings), tint = Duet.colors.textMuted) { tuning = true }
                DuetButton(stringResource(R.string.pcscreen_open), ButtonStyle.Primary, true, description = action.label, onClick = action.run)
            }
        }
    }
    if (tuning) Sheet(stringResource(R.string.ui_pc_stream_settings), { tuning = false }) { settings() }
}

@Composable
private fun Displays(monitors: List<PcMonitor>, shown: Set<String>, locked: Boolean, open: (PcMonitor) -> Unit) {
    val desk = pcDesk(monitors)
    BoxWithConstraints(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
        val scale = minOf(maxWidth / desk.width, DESK_HEIGHT / desk.height)
        Box(Modifier.size(desk.width * scale, desk.height * scale)) {
            monitors.zip(desk.places).forEach { (monitor, place) ->
                val size = Modifier.absoluteOffset(place.first * scale, place.second * scale).size(monitor.width * scale, monitor.height * scale)
                Box(
                    size
                        .padding(Space.xxs)
                        .pressable(SCREEN) { open(monitor) }
                        .background(Brush.linearGradient(listOf(Duet.colors.surfaceOverlay, Duet.colors.surfaceRaised)), SCREEN)
                        .border(1.5.dp, if (monitor.id in shown) Duet.colors.positive else Duet.colors.outlineStrong, SCREEN)
                        .semantics { contentDescription = monitor.name },
                    contentAlignment = Alignment.Center,
                ) {
                    if (locked) DuetIcon(DuetIcons.lock, null, tint = Duet.colors.textMuted, size = Size.iconSmall)
                    else Text(monitor.name, style = TypeScale.caption, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Space.s))
                    if (monitor.primary) Box(Modifier.align(Alignment.BottomCenter).padding(bottom = Space.xs).size(TASKBAR, 2.dp).background(Color(0x55808088), SCREEN))
                }
            }
        }
    }
}

private val DESK_HEIGHT = 184.dp
private val TASKBAR = 28.dp
private val SCREEN = RoundedCornerShape(6.dp)
