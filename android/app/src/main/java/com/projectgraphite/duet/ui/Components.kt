package com.projectgraphite.duet.ui

import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.minimumInteractiveComponentSize
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

enum class ButtonStyle { Primary, Secondary, Quiet, Danger }

@Composable
fun GraphiteButton(label: String, style: ButtonStyle, enabled: Boolean, modifier: Modifier = Modifier, compact: Boolean = false, onClick: () -> Unit) {
    val background = when {
        style != ButtonStyle.Primary -> Color.Transparent
        enabled -> Graphite.Ink
        else -> Graphite.Line
    }
    val content = when (style) {
        ButtonStyle.Primary -> if (enabled) Graphite.Paper else Graphite.Muted
        ButtonStyle.Secondary -> Graphite.Ink
        ButtonStyle.Quiet -> Graphite.Muted
        ButtonStyle.Danger -> Graphite.Danger
    }
    Box(
        modifier
            .minimumInteractiveComponentSize()
            .defaultMinSize(minHeight = if (compact) 36.dp else 44.dp)
            .clip(Graphite.FieldShape)
            .background(background)
            .then(if (style == ButtonStyle.Secondary) Modifier.border(1.dp, Graphite.Line, Graphite.FieldShape) else Modifier)
            .clickable(enabled = enabled, role = Role.Button, onClick = onClick)
            .padding(horizontal = if (compact) 12.dp else 16.dp),
        contentAlignment = Alignment.Center,
    ) {
        Text(label, style = if (compact) Graphite.Small else Graphite.Body, color = if (enabled || style == ButtonStyle.Primary) content else content.copy(alpha = 0.4f), fontWeight = if (style == ButtonStyle.Primary) FontWeight.SemiBold else FontWeight.Normal)
    }
}

@Composable
fun GraphiteToggle(checked: Boolean) {
    val track by animateColorAsState(if (checked) Graphite.Ink else Graphite.Line, label = "track")
    val thumb by animateColorAsState(if (checked) Graphite.Paper else Graphite.Muted, label = "thumb")
    val position by animateDpAsState(if (checked) 21.dp else 3.dp, label = "position")
    Box(
        Modifier
            .size(width = 40.dp, height = 22.dp)
            .clip(CircleShape)
            .background(track),
    ) {
        Box(Modifier.offset(x = position, y = 3.dp).size(16.dp).background(thumb, CircleShape))
    }
}

@Composable
fun Badge(text: String, tone: Color) {
    Row(
        Modifier.heightIn(min = 22.dp).border(1.dp, tone.copy(alpha = 0.4f), CircleShape).padding(horizontal = 8.dp, vertical = 2.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(Modifier.size(6.dp).background(tone, CircleShape))
        Spacer(Modifier.width(6.dp))
        Text(text, style = Graphite.Micro, color = tone)
    }
}

@Composable
fun Eyebrow(text: String, modifier: Modifier = Modifier) =
    Text(text.lowercase(), style = Graphite.Mono, color = Graphite.Faint, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = modifier)

@Composable
fun SectionHeading(title: String, description: String? = null) {
    Column(Modifier.padding(bottom = 10.dp)) {
        Text(title, style = Graphite.H3)
        if (description != null) Text(description, style = Graphite.Small, color = Graphite.Muted)
    }
}

@Composable
fun Card(content: @Composable ColumnScope.() -> Unit) {
    Surface(color = Graphite.Surface, shape = Graphite.CardShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(20.dp), content = content)
    }
}

@Composable
fun PanelRows(rows: List<@Composable () -> Unit>) {
    Surface(color = Graphite.Surface, shape = Graphite.PanelShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
        Column {
            rows.forEachIndexed { index, row ->
                if (index > 0) HorizontalDivider(color = Graphite.LineSoft, thickness = 1.dp)
                Box(Modifier.padding(horizontal = 16.dp, vertical = 14.dp)) { row() }
            }
        }
    }
}

@Composable
fun ChecklistRow(title: String, detail: String, done: Boolean, action: String?, onAction: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().semantics(mergeDescendants = true) { stateDescription = if (done) "Done" else "Not done" },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        StateMark(done)
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(title, style = Graphite.Body)
            Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        if (!done && action != null) {
            Spacer(Modifier.width(12.dp))
            GraphiteButton(action, ButtonStyle.Secondary, true, compact = true, onClick = onAction)
        }
    }
}

@Composable
fun SettingRow(title: String, detail: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(
        Modifier.fillMaxWidth().toggleable(value = checked, role = Role.Switch, onValueChange = onChange),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = Graphite.Body)
            Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        Spacer(Modifier.width(12.dp))
        GraphiteToggle(checked)
    }
}

@Composable
fun StateMark(done: Boolean, size: Dp = 18.dp) {
    Canvas(Modifier.size(size)) {
        val radius = this.size.minDimension / 2
        if (done) {
            drawCircle(Graphite.Live, radius)
            val stroke = Stroke(width = radius * 0.22f, cap = StrokeCap.Round)
            val check = androidx.compose.ui.graphics.Path().apply {
                moveTo(radius * 0.55f, radius * 1.02f)
                lineTo(radius * 0.88f, radius * 1.35f)
                lineTo(radius * 1.48f, radius * 0.7f)
            }
            drawPath(check, Graphite.Paper, style = stroke)
        } else {
            drawCircle(Graphite.Muted, radius - 1.dp.toPx(), style = Stroke(width = 1.5.dp.toPx()))
            drawCircle(Graphite.Muted, radius * 0.18f, center = Offset(radius, radius))
        }
    }
}
