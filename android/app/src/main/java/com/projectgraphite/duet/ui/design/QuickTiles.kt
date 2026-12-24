package com.projectgraphite.duet.ui.design

import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Quick

@Composable
fun QuickActions(quick: List<Quick>) {
    if (quick.isEmpty()) return
    Row(Modifier.fillMaxWidth()) {
        quick.forEach { action ->
            val fill by animateColorAsState(if (action.on) Duet.colors.accent else Duet.colors.surface, motion(Motion.fast), label = "fill")
            val ink by animateColorAsState(if (action.on) Duet.colors.onAccent else Duet.colors.text, motion(Motion.fast), label = "ink")
            Column(
                Modifier.weight(1f).press(action, null).semantics { contentDescription = action.description },
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(Space.s),
            ) {
                Box(Modifier.size(ACTION).background(fill, CircleShape), contentAlignment = Alignment.Center) { DuetIcon(action.icon, null, tint = ink) }
                Text(action.label, style = TypeScale.caption, color = Duet.colors.textMuted, textAlign = TextAlign.Center, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

@Composable
fun QuickSwitches(quick: List<Quick>) {
    if (quick.isEmpty()) return
    val on = stringResource(R.string.ui_on)
    val off = stringResource(R.string.ui_off)
    Row(
        Modifier.fillMaxWidth().height(IntrinsicSize.Max).background(Duet.colors.surface, Shapes.large).padding(Space.xs),
        horizontalArrangement = Arrangement.spacedBy(Space.xs),
    ) {
        quick.forEach { switch ->
            val fill by animateColorAsState(if (switch.on) Duet.colors.accent else Color.Transparent, motion(Motion.fast), label = "fill")
            val ink by animateColorAsState(if (switch.on) Duet.colors.onAccent else Duet.colors.text, motion(Motion.fast), label = "ink")
            Column(
                Modifier.weight(1f).fillMaxHeight().press(switch, if (switch.on) on else off).background(fill, Shapes.medium).heightIn(min = SWITCH).padding(horizontal = Space.xs, vertical = Space.s),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(Space.xs, Alignment.CenterVertically),
            ) {
                DuetIcon(switch.icon, null, tint = ink, size = Size.iconSmall)
                Text(switch.label, style = TypeScale.caption, color = ink, textAlign = TextAlign.Center, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

@Composable
private fun Modifier.press(quick: Quick, state: String?): Modifier {
    val confirm = LocalConfirm.current
    val haptics = LocalHapticFeedback.current
    return pressable(Shapes.medium) {
        quick.unavailable?.let(confirm) ?: run {
            haptics.performHapticFeedback(HapticFeedbackType.ToggleOn)
            quick.run()
            quick.done?.let(confirm)
        }
    }.semantics { (quick.unavailable ?: state)?.let { stateDescription = it } }.alpha(if (quick.unavailable == null) 1f else UNAVAILABLE_ALPHA)
}

private val ACTION = 56.dp
private val SWITCH = 64.dp
private const val UNAVAILABLE_ALPHA = 0.45f
