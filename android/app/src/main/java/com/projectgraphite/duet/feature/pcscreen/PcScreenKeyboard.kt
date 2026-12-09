package com.projectgraphite.duet.feature.pcscreen

import android.text.Editable
import android.text.InputType
import android.text.Selection
import android.view.KeyEvent
import android.view.View
import android.view.inputmethod.BaseInputConnection
import android.view.inputmethod.EditorInfo
import androidx.annotation.StringRes
import com.projectgraphite.duet.R

internal fun pcTextInput(value: String, text: (String) -> Unit, key: (String) -> Unit) {
    val chunk = StringBuilder()
    var index = 0
    while (index < value.length) {
        val code = value.codePointAt(index)
        index += Character.charCount(code)
        if (Character.isISOControl(code)) {
            val name = when (code) {
                '\n'.code -> "enter"
                '\r'.code -> "enter".takeUnless { index < value.length && value[index] == '\n' }
                '\t'.code -> "tab"
                else -> null
            }
            if (name != null) {
                if (chunk.isNotEmpty()) text(chunk.toString())
                chunk.clear()
                key(name)
            }
        } else {
            if (chunk.length + Character.charCount(code) > 256) {
                text(chunk.toString())
                chunk.clear()
            }
            chunk.appendCodePoint(code)
        }
    }
    if (chunk.isNotEmpty()) text(chunk.toString())
}

internal fun pcTextChange(sent: String, now: String, text: (String) -> Unit, key: (String) -> Unit) {
    val same = sent.commonPrefixWith(now).length
    repeat(sent.codePointCount(same, sent.length)) { key("backspace") }
    if (same < now.length) text(now.substring(same))
}

internal class PcScreenInputConnection(
    view: View,
    private val text: (String) -> Unit,
    private val key: (String) -> Unit,
    private val physical: (KeyEvent) -> Boolean,
) : BaseInputConnection(view, true) {
    private val composing = Editable.Factory.getInstance().newEditable("").also { Selection.setSelection(it, 0) }
    private var sent = ""

    override fun getEditable(): Editable = composing

    override fun setComposingText(text: CharSequence, newCursorPosition: Int) = super.setComposingText(text, newCursorPosition).also { send() }

    override fun commitText(text: CharSequence, newCursorPosition: Int) = super.commitText(text, newCursorPosition).also { send() }

    override fun finishComposingText() = super.finishComposingText().also { send() }

    private fun send() {
        pcTextChange(sent, composing.toString(), text, key)
        if (BaseInputConnection.getComposingSpanStart(composing) < 0) {
            composing.clear()
            Selection.setSelection(composing, 0)
        }
        sent = composing.toString()
    }

    override fun deleteSurroundingText(beforeLength: Int, afterLength: Int): Boolean {
        if (composing.isNotEmpty()) return super.deleteSurroundingText(beforeLength, afterLength).also { send() }
        repeat(beforeLength.coerceIn(0, 32)) { key("backspace") }
        repeat(afterLength.coerceIn(0, 32)) { key("delete") }
        return true
    }

    override fun deleteSurroundingTextInCodePoints(beforeLength: Int, afterLength: Int): Boolean =
        if (composing.isNotEmpty()) super.deleteSurroundingTextInCodePoints(beforeLength, afterLength).also { send() }
        else deleteSurroundingText(beforeLength, afterLength)

    override fun performEditorAction(actionCode: Int): Boolean {
        finishComposingText()
        key("enter")
        return true
    }

    override fun sendKeyEvent(event: KeyEvent): Boolean = physical(event) || super.sendKeyEvent(event)

    companion object {
        fun configure(info: EditorInfo) {
            info.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE
            info.imeOptions = EditorInfo.IME_FLAG_NO_EXTRACT_UI or EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING or EditorInfo.IME_FLAG_NO_FULLSCREEN
            info.initialSelStart = 0
            info.initialSelEnd = 0
        }
    }
}

internal fun pcKeyName(code: Int): String? = when (code) {
    KeyEvent.KEYCODE_ESCAPE -> "escape"
    KeyEvent.KEYCODE_TAB -> "tab"
    KeyEvent.KEYCODE_ENTER, KeyEvent.KEYCODE_NUMPAD_ENTER -> "enter"
    KeyEvent.KEYCODE_DEL -> "backspace"
    KeyEvent.KEYCODE_FORWARD_DEL -> "delete"
    KeyEvent.KEYCODE_DPAD_LEFT -> "left"
    KeyEvent.KEYCODE_DPAD_RIGHT -> "right"
    KeyEvent.KEYCODE_DPAD_UP -> "up"
    KeyEvent.KEYCODE_DPAD_DOWN -> "down"
    KeyEvent.KEYCODE_MOVE_HOME -> "home"
    KeyEvent.KEYCODE_MOVE_END -> "end"
    KeyEvent.KEYCODE_PAGE_UP -> "pageup"
    KeyEvent.KEYCODE_PAGE_DOWN -> "pagedown"
    KeyEvent.KEYCODE_INSERT -> "insert"
    KeyEvent.KEYCODE_SYSRQ -> "printscreen"
    KeyEvent.KEYCODE_CAPS_LOCK -> "capslock"
    KeyEvent.KEYCODE_NUM_LOCK -> "numlock"
    KeyEvent.KEYCODE_SCROLL_LOCK -> "scrolllock"
    KeyEvent.KEYCODE_BREAK -> "pause"
    KeyEvent.KEYCODE_MENU -> "menu"
    in KeyEvent.KEYCODE_F1..KeyEvent.KEYCODE_F12 -> "f${code - KeyEvent.KEYCODE_F1 + 1}"
    else -> null
}

internal fun pcChordKey(code: Int): String? = when (code) {
    in KeyEvent.KEYCODE_A..KeyEvent.KEYCODE_Z -> ('a' + (code - KeyEvent.KEYCODE_A)).toString()
    in KeyEvent.KEYCODE_0..KeyEvent.KEYCODE_9 -> ('0' + (code - KeyEvent.KEYCODE_0)).toString()
    KeyEvent.KEYCODE_SPACE -> "space"
    KeyEvent.KEYCODE_MINUS -> "minus"
    KeyEvent.KEYCODE_EQUALS -> "equals"
    KeyEvent.KEYCODE_LEFT_BRACKET -> "leftbracket"
    KeyEvent.KEYCODE_RIGHT_BRACKET -> "rightbracket"
    KeyEvent.KEYCODE_BACKSLASH -> "backslash"
    KeyEvent.KEYCODE_SEMICOLON -> "semicolon"
    KeyEvent.KEYCODE_APOSTROPHE -> "apostrophe"
    KeyEvent.KEYCODE_COMMA -> "comma"
    KeyEvent.KEYCODE_PERIOD -> "period"
    KeyEvent.KEYCODE_SLASH -> "slash"
    KeyEvent.KEYCODE_GRAVE -> "grave"
    else -> null
}

internal enum class PcModifierState { Armed, Locked }

internal class PcModifiers {
    var states = emptyMap<String, PcModifierState>()
        private set

    fun tap(name: String) {
        states = when (states[name]) {
            null -> states + (name to PcModifierState.Armed)
            PcModifierState.Armed -> states + (name to PcModifierState.Locked)
            PcModifierState.Locked -> states - name
        }
    }

    fun sendsKey(name: String) = name !in PC_MODIFIER_KEYS || name == "win" && states[name] == PcModifierState.Armed

    fun take() = states.keys.toList().also { clearArmed() }

    fun clearArmed() {
        states = states.filterValues { it == PcModifierState.Locked }
    }

    fun reset() {
        states = emptyMap()
    }
}

internal enum class PcTyping(@StringRes val label: Int, @StringRes val hint: Int) {
    Live(R.string.pcscreen_typing_live, R.string.pcscreen_typing_live_hint),
    Preview(R.string.pcscreen_typing_preview, R.string.pcscreen_typing_preview_hint),
    Compose(R.string.pcscreen_typing_compose, R.string.pcscreen_typing_compose_hint),
}

internal fun pcTyping(preview: Boolean, compose: Boolean) = when {
    compose -> PcTyping.Compose
    preview -> PcTyping.Preview
    else -> PcTyping.Live
}

internal class PcKeyCap(val name: String, val label: String, val shifted: String? = null, val width: Float = 1f) {
    val letter get() = name.length == 1 && name[0] in 'a'..'z'
}

private fun pcCharacterKeys(plain: String, shifted: String) =
    plain.indices.map { PcKeyCap(checkNotNull(pcTextKey(plain[it].toString())), plain[it].toString(), shifted[it].toString()) }

internal val PC_KEYBOARD: List<List<PcKeyCap>> = listOf(
    listOf(PcKeyCap("escape", "Esc")) + (1..12).map { PcKeyCap("f$it", "F$it") } +
        listOf(PcKeyCap("printscreen", "PrtSc"), PcKeyCap("insert", "Ins"), PcKeyCap("delete", "Del")),
    pcCharacterKeys("`1234567890-=", "~!@#$%^&*()_+") + listOf(PcKeyCap("backspace", "Backspace", width = 2f), PcKeyCap("home", "Home")),
    listOf(PcKeyCap("tab", "Tab", width = 1.5f)) + pcCharacterKeys("qwertyuiop[]", "QWERTYUIOP{}") +
        listOf(PcKeyCap("backslash", "\\", "|", 1.5f), PcKeyCap("pageup", "PgUp")),
    listOf(PcKeyCap("capslock", "Caps", width = 1.75f)) + pcCharacterKeys("asdfghjkl;'", "ASDFGHJKL:\"") +
        listOf(PcKeyCap("enter", "Enter", width = 2.25f), PcKeyCap("pagedown", "PgDn")),
    listOf(PcKeyCap("shift", "Shift", width = 2.25f)) + pcCharacterKeys("zxcvbnm,./", "ZXCVBNM<>?") +
        listOf(PcKeyCap("shift", "Shift", width = 1.75f), PcKeyCap("up", "↑"), PcKeyCap("end", "End")),
    listOf(PcKeyCap("ctrl", "Ctrl", width = 1.25f), PcKeyCap("win", "Win", width = 1.25f), PcKeyCap("alt", "Alt", width = 1.25f),
        PcKeyCap("space", "Space", width = 6.25f), PcKeyCap("alt", "Alt"), PcKeyCap("menu", "Menu"), PcKeyCap("ctrl", "Ctrl"),
        PcKeyCap("left", "←"), PcKeyCap("down", "↓"), PcKeyCap("right", "→")),
)

internal fun pcKeyLabel(key: PcKeyCap, shift: Boolean, capsLock: Boolean) = when {
    key.letter -> if (shift != capsLock) key.shifted else key.label
    shift && key.shifted != null -> key.shifted
    else -> key.label
} ?: key.label

internal fun pcKeyText(key: PcKeyCap, shift: Boolean, capsLock: Boolean) = when {
    key.name == "space" -> " "
    key.shifted == null -> null
    else -> pcKeyLabel(key, shift, capsLock)
}

internal fun pcDropLast(value: String) = if (value.isEmpty()) value else value.substring(0, value.offsetByCodePoints(value.length, -1))

internal fun pcPreview(shown: String, typed: String) = (shown + typed).let { it.substring(it.length - minOf(it.length, 160)) }

internal fun pcPreviewKey(shown: String, key: String) = when (key) {
    "backspace" -> pcDropLast(shown)
    "enter" -> pcPreview(shown, "↵")
    else -> shown
}

internal fun pcTextKey(value: String): String? {
    val character = value.singleOrNull() ?: return null
    return when (character) {
        in 'a'..'z', in 'A'..'Z', in '0'..'9' -> character.lowercaseChar().toString()
        ' ' -> "space"
        '-' -> "minus"
        '=' -> "equals"
        '[' -> "leftbracket"
        ']' -> "rightbracket"
        '\\' -> "backslash"
        ';' -> "semicolon"
        '\'' -> "apostrophe"
        ',' -> "comma"
        '.' -> "period"
        '/' -> "slash"
        '`' -> "grave"
        else -> null
    }
}
