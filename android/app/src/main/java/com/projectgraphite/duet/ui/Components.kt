package com.projectgraphite.duet.ui

import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.minimumInteractiveComponentSize
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Tone

enum class ButtonStyle { Primary, Secondary, Quiet, Danger }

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
            .then(if (style == ButtonStyle.Secondary || (style == ButtonStyle.Primary && !enabled)) Modifier.border(1.dp, Graphite.Line, Graphite.FieldShape) else Modifier)
            .clickable(enabled = enabled, role = Role.Button, onClick = onClick)
            .semantics { description?.let { contentDescription = it } }
            .padding(horizontal = if (compact) Graphite.Space3 else Graphite.Space4, vertical = Graphite.Space2),
        contentAlignment = Alignment.Center,
    ) {
        Text(label, style = if (compact) Graphite.Small else Graphite.Body, color = content, fontWeight = if (style == ButtonStyle.Primary) FontWeight.SemiBold else FontWeight.Medium)
    }
}

val LocalConfirm = staticCompositionLocalOf<(String) -> Unit> { { } }

@Composable
fun ActionButton(action: HomeAction, style: ButtonStyle, modifier: Modifier = Modifier, compact: Boolean = false, showReason: Boolean = true) {
    val haptics = LocalHapticFeedback.current
    val confirm = LocalConfirm.current
    Column(modifier) {
        GraphiteButton(action.label, style, action.unavailable == null, Modifier.fillMaxWidth(), compact = compact) {
            haptics.performHapticFeedback(HapticFeedbackType.LongPress)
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
fun NavRow(title: String, value: String?, mark: String = "›", state: String? = null, badge: (@Composable () -> Unit)? = null, onClick: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = 48.dp).clip(Graphite.FieldShape).clickable(role = Role.Button, onClick = onClick).semantics { state?.let { stateDescription = it } },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f))
        value?.let { Text(it, style = Graphite.Small, color = Graphite.Muted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(horizontal = Graphite.Space2)) }
        badge?.let {
            it()
            Spacer(Modifier.width(Graphite.Space2))
        }
        Text(mark, style = Graphite.H2, color = Graphite.Muted)
    }
}

@Composable
fun ChoiceRow(title: String, options: List<String>, selected: Int, enabled: Boolean, onPick: (Int) -> Unit) {
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
        Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium)
        Row(Modifier.fillMaxWidth().selectableGroup(), horizontalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
            options.forEachIndexed { index, option ->
                val chosen = index == selected
                Box(
                    Modifier
                        .weight(1f)
                        .heightIn(min = 48.dp)
                        .clip(Graphite.FieldShape)
                        .background(if (chosen) Graphite.Ink else Color.Transparent)
                        .border(1.dp, if (chosen) Graphite.Ink else Graphite.Line, Graphite.FieldShape)
                        .selectable(chosen, enabled = enabled, role = Role.RadioButton) { onPick(index) },
                    contentAlignment = Alignment.Center,
                ) {
                    Text(option, style = Graphite.Small, fontWeight = FontWeight.Medium, color = when {
                        !enabled -> Graphite.Faint
                        chosen -> Graphite.Paper
                        else -> Graphite.Ink
                    }, maxLines = 1)
                }
            }
        }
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
        Text(text, style = Graphite.Micro, color = tone)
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
        Column(Modifier.fillMaxWidth().semantics(mergeDescendants = true) { }) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f))
                if (badge != null) {
                    Spacer(Modifier.width(Graphite.Space3))
                    badge()
                }
            }
            if (detail != null) Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        trailing?.invoke()
    }
}

@Composable
fun ToggleRow(title: String, detail: String?, checked: Boolean, enabled: Boolean = true, onChange: (Boolean) -> Unit) {
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = 48.dp)
            .toggleable(value = checked, enabled = enabled, role = Role.Switch, onValueChange = onChange)
            .semantics { stateDescription = if (checked) "On" else "Off" },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = Graphite.Body, fontWeight = FontWeight.Medium, color = if (enabled) Graphite.Ink else Graphite.Faint)
            detail?.let { Text(it, style = Graphite.Small, color = Graphite.Muted) }
        }
        Spacer(Modifier.width(Graphite.Space3))
        GraphiteToggle(checked)
    }
}

@Composable
fun GraphiteToggle(checked: Boolean) {
    val track by animateColorAsState(if (checked) Graphite.Ink else Graphite.Line, label = "track")
    val thumb by animateColorAsState(if (checked) Graphite.Paper else Graphite.Muted, label = "thumb")
    val position by animateDpAsState(if (checked) 21.dp else 3.dp, label = "position")
    Box(Modifier.size(width = 40.dp, height = 22.dp).clip(CircleShape).background(track)) {
        Box(Modifier.offset(x = position, y = 3.dp).size(16.dp).background(thumb, CircleShape))
    }
}

@Composable
fun Expander(title: String, expanded: Boolean, onToggle: () -> Unit) {
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = 48.dp)
            .clip(Graphite.FieldShape)
            .clickable(role = Role.Button, onClick = onToggle)
            .semantics { stateDescription = if (expanded) "Expanded" else "Collapsed" },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(title, style = Graphite.Small, color = Graphite.Muted, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f))
        Text(if (expanded) "Hide" else "Show", style = Graphite.Small, color = Graphite.Muted)
    }
}

@Composable
fun NeedRow(title: String, why: String, optional: Boolean, note: String?, label: String, onClick: () -> Unit) {
    ItemRow(title, why, badge = if (optional) { { StatusBadge("Optional", Graphite.Muted) } } else null) {
        note?.let { Text(it, style = Graphite.Small, color = Graphite.Ink) }
        GraphiteButton(label, ButtonStyle.Secondary, true, compact = true, description = "$label: $title", onClick = onClick)
    }
}
