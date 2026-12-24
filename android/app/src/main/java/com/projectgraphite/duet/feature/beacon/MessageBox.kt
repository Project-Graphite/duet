package com.projectgraphite.duet.feature.beacon

import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.InputTransformation
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.text.input.maxLengthTrim
import androidx.compose.foundation.text.input.rememberTextFieldState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.ui.design.*

@Composable
internal fun MessageBox(
    feature: BeaconFeature, draft: String, hint: String, description: String, sendDescription: String, enabled: Boolean,
    note: (written: Boolean) -> Pair<String, Color>?, stop: Pair<String, () -> Unit>? = null, send: (TextFieldState) -> Unit,
) {
    val haptics = LocalHapticFeedback.current
    val text = rememberTextFieldState(feature.draft(draft))
    LaunchedEffect(text) { snapshotFlow { text.text.toString() }.collect { feature.keep(draft, it) } }
    val length = text.text.length
    val written = text.text.isNotBlank()
    val stopping = stop.takeIf { !written }
    val ready = stopping != null || enabled && written
    val actionDescription = stopping?.first ?: sendDescription
    val fill by animateColorAsState(if (ready) Duet.colors.accent else Duet.colors.surfaceRaised, motion(Motion.fast), label = "send")
    val under = if (length > MAX_PROMPT - COUNTER_FROM) "%,d / %,d".format(length, MAX_PROMPT) to if (length >= MAX_PROMPT) Duet.colors.danger else Duet.colors.textMuted else note(written)
    Column(Modifier.widthIn(max = READING_WIDTH).fillMaxWidth().padding(horizontal = Space.m, vertical = Space.s), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Row(Modifier.clip(RoundedCornerShape(Radius.xl)).background(Duet.colors.surface).padding(Space.xs), verticalAlignment = Alignment.Bottom) {
            BasicTextField(
                state = text,
                inputTransformation = InputTransformation.maxLengthTrim(MAX_PROMPT),
                lineLimits = TextFieldLineLimits.MultiLine(1, 6),
                textStyle = TypeScale.body.copy(color = Duet.colors.text),
                cursorBrush = SolidColor(Duet.colors.text),
                decorator = { field ->
                    Box(contentAlignment = Alignment.CenterStart) {
                        if (length == 0) Text(hint, style = TypeScale.body, color = Duet.colors.textFaint, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        field()
                    }
                },
                modifier = Modifier.weight(1f).heightIn(min = Size.touch).padding(horizontal = Space.m, vertical = 13.dp).semantics { contentDescription = description },
            )
            Box(
                Modifier
                    .size(Size.touch)
                    .pressable(CircleShape, ready, onClickLabel = actionDescription) {
                        haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                        if (stopping != null) stopping.second() else send(text)
                    }
                    .padding(Space.xs)
                    .background(fill, CircleShape)
                    .semantics { contentDescription = actionDescription },
                contentAlignment = Alignment.Center,
            ) { DuetIcon(if (stopping != null) DuetIcons.stop else DuetIcons.arrowUp, null, tint = if (ready) Duet.colors.onAccent else Duet.colors.textFaint, size = Size.iconSmall) }
        }
        under?.let { (words, colour) -> StatusText(words, TypeScale.caption, colour, Modifier.padding(horizontal = Space.m)) }
    }
}

private const val COUNTER_FROM = 1_000
