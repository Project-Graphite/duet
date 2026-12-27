package com.projectgraphite.duet.feature.mods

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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.InputTransformation
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.text.input.clearText
import androidx.compose.foundation.text.input.maxLengthTrim
import androidx.compose.foundation.text.input.rememberTextFieldState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.*

@Composable
internal fun ModWrite(laid: Laid, row: WriteRow, acting: ModActing, around: List<Laid>, notes: List<String>, sent: () -> Unit = { }) {
    val haptics = LocalHapticFeedback.current
    val draft = "${laid.place}/${laid.key}"
    val text = rememberTextFieldState(acting.feature.draft(draft))
    LaunchedEffect(text) { snapshotFlow { text.text.toString() }.collect { acting.feature.draft(draft, it) } }
    val length = text.text.length
    val isWritten = text.text.isNotBlank()
    val busy = !row.keep && (laid.place to row.press) in acting.asking.value
    val ready = isWritten && !busy && (row.keep || !acting.away)
    val hint = row.hint.ifEmpty { stringResource(R.string.mod_write) }
    val send = row.send.ifEmpty { stringResource(R.string.mod_send) }
    val under = when {
        row.most != null && length > row.most - row.most / COUNTED_PART -> "%,d / %,d".format(length, row.most) to if (length >= row.most) Duet.colors.danger else Duet.colors.textMuted
        busy -> stringResource(R.string.mod_sending) to Duet.colors.textMuted
        isWritten && acting.away -> stringResource(if (row.keep) R.string.mod_waits_for_pc else R.string.not_connected_to_pc) to Duet.colors.textMuted
        isWritten && notes.isNotEmpty() -> notes.joinToString("\n") to Duet.colors.textMuted
        else -> null
    }
    val put = {
        haptics.performHapticFeedback(HapticFeedbackType.Confirm)
        val chosen = acting.chosen(around)
        if (row.keep) {
            acting.feature.write(laid.place, row, text.text.toString(), chosen)
            text.clearText()
        } else {
            val sending = text.text.toString()
            acting.feature.press(laid.place, row.press, sending, chosen) { if (text.text.toString() == sending) text.clearText() }
        }
        sent()
    }
    Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Row(Modifier.clip(RoundedCornerShape(Radius.xl)).background(Duet.colors.surface).padding(Space.xs), verticalAlignment = Alignment.Bottom) {
            BasicTextField(
                state = text,
                inputTransformation = row.most?.let { InputTransformation.maxLengthTrim(it) },
                lineLimits = TextFieldLineLimits.MultiLine(row.lines.coerceIn(1, MOST_LINES), MOST_LINES),
                textStyle = TypeScale.body.copy(color = Duet.colors.text),
                cursorBrush = SolidColor(Duet.colors.text),
                decorator = { field ->
                    Box(contentAlignment = if (row.lines > 1) Alignment.TopStart else Alignment.CenterStart) {
                        if (length == 0) Text(hint, style = TypeScale.body, color = Duet.colors.textFaint, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        field()
                    }
                },
                modifier = Modifier.weight(1f).heightIn(min = Size.touch).padding(horizontal = Space.m, vertical = 13.dp).semantics { contentDescription = hint },
            )
            if (row.lines > 1) {
                DuetButton(send, ButtonStyle.Primary, ready, Modifier.padding(end = Space.s, bottom = Space.s), onClick = put)
            } else {
                val fill by animateColorAsState(if (ready) Duet.colors.accent else Duet.colors.surfaceRaised, motion(Motion.fast), label = "send")
                Box(
                    Modifier.size(Size.touch).pressable(CircleShape, ready, onClickLabel = send, onClick = put).padding(Space.xs).background(fill, CircleShape).semantics { contentDescription = send },
                    contentAlignment = Alignment.Center,
                ) { DuetIcon(DuetIcons.arrowUp, null, tint = if (ready) Duet.colors.onAccent else Duet.colors.textFaint, size = Size.iconSmall) }
            }
        }
        under?.let { (words, colour) -> StatusText(words, TypeScale.caption, colour, Modifier.padding(horizontal = Space.m)) }
    }
}

@Composable
internal fun ModMine(key: String, text: String, modifier: Modifier = Modifier, under: (@Composable () -> Unit)? = null) {
    var whole by rememberSaveable(key) { mutableStateOf(false) }
    var cut by remember(key) { mutableStateOf(false) }
    val you = stringResource(R.string.mod_you)
    Column(modifier.fillMaxWidth().padding(start = BUBBLE_MARGIN), horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Surface(color = Duet.colors.surfaceRaised, contentColor = Duet.colors.text, shape = BUBBLE) {
            Column(Modifier.animatedSize().padding(horizontal = Space.l, vertical = Space.m)) {
                SelectionContainer {
                    Text(
                        text, Modifier.semantics { stateDescription = you }, style = TypeScale.body, maxLines = if (whole) Int.MAX_VALUE else BUBBLE_LINES, overflow = TextOverflow.Ellipsis,
                        onTextLayout = { cut = it.hasVisualOverflow },
                    )
                }
                if (cut || whole) DuetButton(stringResource(if (whole) R.string.mod_show_less else R.string.mod_show_all), ButtonStyle.Quiet, true, compact = true) { whole = !whole }
            }
        }
        under?.invoke()
    }
}

@Composable
internal fun ModLeaving(kept: KeptText, acting: ModActing, modifier: Modifier = Modifier) = ModMine(kept.once, kept.text, modifier) {
    StatusText(
        when (kept.standing) {
            Standing.Waiting -> kept.words ?: stringResource(if (acting.away) R.string.mod_waits_for_pc else R.string.mod_waiting)
            Standing.Sending -> stringResource(R.string.mod_sending)
            Standing.Sent -> stringResource(R.string.mod_sent)
            Standing.Unsure -> kept.words ?: stringResource(R.string.mod_unsure)
            Standing.Failed -> kept.words.orEmpty()
        },
        TypeScale.caption, if (kept.standing == Standing.Failed) Duet.colors.danger else Duet.colors.textMuted,
    )
    if (kept.returns) Row {
        DuetButton(stringResource(R.string.mod_take_back), ButtonStyle.Quiet, true, compact = true) { acting.feature.takeBack(kept) }
        if (kept.standing != Standing.Waiting) DuetButton(stringResource(R.string.mod_try_again), ButtonStyle.Quiet, true, compact = true) { acting.feature.sendAgain(kept) }
    }
}

private val BUBBLE = RoundedCornerShape(topStart = Radius.l, topEnd = Radius.l, bottomEnd = Space.xs, bottomStart = Radius.l)
private val BUBBLE_MARGIN = 48.dp
private const val BUBBLE_LINES = 12
private const val MOST_LINES = 6
private const val COUNTED_PART = 8
