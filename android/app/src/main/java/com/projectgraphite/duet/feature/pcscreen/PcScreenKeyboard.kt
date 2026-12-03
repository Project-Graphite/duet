package com.projectgraphite.duet.feature.pcscreen

import android.text.Editable
import android.text.InputType
import android.text.Selection
import android.view.KeyEvent
import android.view.View
import android.view.inputmethod.BaseInputConnection
import android.view.inputmethod.EditorInfo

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

internal class PcScreenInputConnection(
    view: View,
    private val text: (String) -> Unit,
    private val key: (String) -> Unit,
    private val physical: (KeyEvent) -> Boolean,
) : BaseInputConnection(view, true) {
    private val composing = Editable.Factory.getInstance().newEditable("").also { Selection.setSelection(it, 0) }

    override fun getEditable(): Editable = composing

    override fun commitText(text: CharSequence, newCursorPosition: Int): Boolean {
        val committed = super.commitText(text, newCursorPosition)
        if (committed) sendEditable()
        return committed
    }

    override fun finishComposingText(): Boolean {
        val finished = super.finishComposingText()
        if (finished) sendEditable()
        return finished
    }

    private fun sendEditable() {
        if (composing.isEmpty()) return
        text(composing.toString())
        composing.clear()
        Selection.setSelection(composing, 0)
    }

    override fun deleteSurroundingText(beforeLength: Int, afterLength: Int): Boolean {
        if (composing.isNotEmpty()) return super.deleteSurroundingText(beforeLength, afterLength)
        repeat(beforeLength.coerceIn(0, 32)) { key("backspace") }
        repeat(afterLength.coerceIn(0, 32)) { key("delete") }
        return true
    }

    override fun deleteSurroundingTextInCodePoints(beforeLength: Int, afterLength: Int): Boolean =
        if (composing.isNotEmpty()) super.deleteSurroundingTextInCodePoints(beforeLength, afterLength)
        else deleteSurroundingText(beforeLength, afterLength)

    override fun performEditorAction(actionCode: Int): Boolean {
        finishComposingText()
        key("enter")
        return true
    }

    override fun sendKeyEvent(event: KeyEvent): Boolean = physical(event) || super.sendKeyEvent(event)

    companion object {
        fun configure(info: EditorInfo) {
            info.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS or
                InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD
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
