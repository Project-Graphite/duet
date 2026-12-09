package com.projectgraphite.duet.feature.pcscreen

import android.view.HapticFeedbackConstants
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
internal fun PcTypingBar(typing: PcTyping, preview: String, draft: String, editable: Boolean, onDraft: (String) -> Unit, onSend: () -> Unit, onClear: () -> Unit) {
    val colors = Duet.colors
    val textToSend = stringResource(R.string.pcscreen_text_to_send)
    Column(Modifier.background(colors.surface).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal))) {
        Box(Modifier.fillMaxWidth().height(1.dp).background(colors.outlineStrong))
        Row(Modifier.fillMaxWidth().padding(start = Space.m), verticalAlignment = Alignment.CenterVertically) {
            if (typing == PcTyping.Compose) {
                val focus = remember { FocusRequester() }
                val ime = LocalSoftwareKeyboardController.current
                if (editable) LaunchedEffect(Unit) {
                    focus.requestFocus()
                    ime?.show()
                }
                BasicTextField(
                    draft, onDraft,
                    Modifier.weight(1f).padding(vertical = Space.s).focusRequester(focus).semantics { contentDescription = textToSend },
                    readOnly = !editable,
                    textStyle = TypeScale.body.copy(color = colors.text),
                    cursorBrush = SolidColor(colors.accent),
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send),
                    keyboardActions = KeyboardActions(onSend = { onSend() }),
                    maxLines = 4,
                    decorationBox = { field ->
                        Box {
                            if (draft.isEmpty()) Text(stringResource(R.string.pcscreen_write_then_send), style = TypeScale.body, color = colors.textFaint)
                            field()
                        }
                    },
                )
                if (draft.isNotEmpty()) IconAction(DuetIcons.close, stringResource(R.string.pcscreen_clear_text), tint = colors.textMuted, onClick = onClear)
                IconAction(DuetIcons.send, stringResource(R.string.pcscreen_send_to_pc), enabled = draft.isNotEmpty(), tint = colors.accent, mirrorInRtl = true, onClick = onSend)
            } else {
                Text(
                    preview.ifEmpty { stringResource(R.string.pcscreen_preview_placeholder) }, Modifier.weight(1f).padding(vertical = Space.s),
                    style = TypeScale.body, color = if (preview.isEmpty()) colors.textFaint else colors.text,
                    maxLines = 1, overflow = TextOverflow.StartEllipsis,
                )
                IconAction(DuetIcons.close, stringResource(R.string.pcscreen_clear_preview), enabled = preview.isNotEmpty(), tint = colors.textMuted, onClick = onClear)
            }
        }
    }
}

@Composable
internal fun PcFullKeyboard(
    states: Map<String, PcModifierState>,
    capsLock: Boolean,
    elevated: Boolean,
    onKey: (PcKeyCap) -> Unit,
    onSas: () -> Unit,
    onSwap: () -> Unit,
    onDismiss: () -> Unit,
) {
    val colors = Duet.colors
    val configuration = LocalConfiguration.current
    val rowHeight = if (configuration.screenWidthDp > configuration.screenHeightDp) 34.dp else 42.dp
    val shift = "shift" in states
    Column(
        Modifier.background(colors.surface).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal + WindowInsetsSides.Bottom)),
    ) {
        Box(Modifier.fillMaxWidth().height(1.dp).background(colors.outlineStrong))
        Row(Modifier.fillMaxWidth().height(44.dp).padding(start = Space.s), verticalAlignment = Alignment.CenterVertically) {
            if (elevated) PcKey(Modifier.padding(end = Space.xs).height(32.dp), "Ctrl+Alt+Del", null, false, false, onSas)
            Box(Modifier.weight(1f))
            PcBarButton(DuetIcons.phone, stringResource(R.string.pcscreen_phone_keyboard), onSwap)
            PcBarButton(DuetIcons.chevron, stringResource(R.string.pcscreen_hide_keyboard), onDismiss)
        }
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
            Column(Modifier.padding(start = 3.dp, end = 3.dp, bottom = 3.dp), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                for (row in PC_KEYBOARD) {
                    Row(Modifier.fillMaxWidth().height(rowHeight), horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                        for (key in row) {
                            val on = if (key.name == "capslock") capsLock else null
                            PcKey(
                                Modifier.weight(key.width).fillMaxHeight(), pcKeyLabel(key, shift, capsLock), states[key.name] ?: on?.takeIf { it }?.let { PcModifierState.Locked },
                                key.name in PC_MODIFIER_KEYS || key.name == "capslock", key.name !in PC_MODIFIER_KEYS && key.name != "capslock",
                            ) { onKey(key) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun PcKey(modifier: Modifier, label: String, state: PcModifierState?, toggles: Boolean, repeats: Boolean, onPress: () -> Unit) {
    val colors = Duet.colors
    val view = LocalView.current
    val press by rememberUpdatedState(onPress)
    var down by remember { mutableStateOf(false) }
    val locked = state == PcModifierState.Locked
    val armed = state == PcModifierState.Armed
    val ink = if (locked) colors.onAccent else colors.text
    val keyLabel = ARROW_KEYS[label]?.second?.let { stringResource(it) } ?: label
    val keyState = if (toggles) stringResource(if (locked) R.string.pcscreen_key_locked else if (armed) R.string.pcscreen_key_armed else R.string.pcscreen_key_off) else null
    Box(
        modifier
            .clip(Shapes.small)
            .background(if (locked) colors.accent else if (armed || down) colors.accentSoft else colors.surfaceRaised)
            .border(1.dp, if (armed) colors.accent else colors.outline, Shapes.small)
            .pointerInput(repeats) {
                awaitEachGesture {
                    awaitFirstDown().consume()
                    down = true
                    view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                    press()
                    try {
                        if (repeats) {
                            var wait = 400L
                            var released = false
                            while (!released) {
                                withTimeoutOrNull(wait) {
                                    waitForUpOrCancellation()
                                    released = true
                                }
                                if (!released) press()
                                wait = 45L
                            }
                        } else {
                            waitForUpOrCancellation()
                        }
                    } finally {
                        down = false
                    }
                }
            }
            .semantics {
                role = Role.Button
                contentDescription = keyLabel
                keyState?.let { stateDescription = it }
                onClick { press(); true }
            }
            .padding(horizontal = 2.dp),
        contentAlignment = Alignment.Center,
    ) {
        val arrow = ARROW_KEYS[label]
        if (arrow != null) DuetIcon(DuetIcons.arrowUp, null, Modifier.rotate(arrow.first), ink, Size.iconSmall)
        else if (label != "Space") BasicText(
            label, style = TypeScale.label.copy(color = ink), maxLines = 1,
            autoSize = TextAutoSize.StepBased(minFontSize = 7.sp, maxFontSize = 14.sp, stepSize = 0.5.sp),
        )
    }
}
