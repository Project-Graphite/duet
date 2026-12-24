package com.projectgraphite.duet.ui.design

import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.core.Quick

@Composable
fun QuickTiles(quick: List<Quick>) {
    if (quick.isNotEmpty()) EvenGrid(quick, TILE_MIN, Space.s) { tile, modifier -> QuickTile(tile, modifier) }
}

@Composable
private fun QuickTile(quick: Quick, modifier: Modifier) {
    val confirm = LocalConfirm.current
    val haptics = LocalHapticFeedback.current
    val fill by animateColorAsState(if (quick.on) Duet.colors.accent else Duet.colors.surface, motion(Motion.fast), label = "fill")
    val ink by animateColorAsState(if (quick.on) Duet.colors.onAccent else Duet.colors.text, motion(Motion.fast), label = "ink")
    Column(
        modifier
            .pressable(Shapes.large) {
                quick.unavailable?.let(confirm) ?: run {
                    haptics.performHapticFeedback(HapticFeedbackType.ToggleOn)
                    quick.run()
                    quick.done?.let(confirm)
                }
            }
            .background(fill, Shapes.large)
            .semantics { quick.unavailable?.let { stateDescription = it } }
            .heightIn(min = 84.dp)
            .padding(horizontal = Space.xs, vertical = Space.m)
            .alpha(if (quick.unavailable == null) 1f else UNAVAILABLE_ALPHA),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(Space.s, Alignment.CenterVertically),
    ) {
        DuetIcon(quick.icon, null, tint = ink)
        Text(quick.label, style = TypeScale.caption, color = ink, textAlign = TextAlign.Center, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
}

private val TILE_MIN = 72.dp
private const val UNAVAILABLE_ALPHA = 0.45f
