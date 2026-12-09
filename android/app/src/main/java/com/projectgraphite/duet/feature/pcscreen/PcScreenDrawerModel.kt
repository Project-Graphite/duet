package com.projectgraphite.duet.feature.pcscreen

import androidx.annotation.StringRes
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText

internal class PcDrawerRows(val display: Boolean, val ctrlAltDel: Boolean, val awayLine: Boolean, val keyboardShortcut: Boolean)

internal fun pcDrawerRows(monitors: Int, elevated: Boolean, away: Boolean, mode: PcInputMode) =
    PcDrawerRows(monitors > 1, elevated, away, mode == PcInputMode.Trackpad)

internal fun pcMonitorPortrait(monitor: PcMonitor) = monitor.height > monitor.width

internal fun pcMonitorResolution(monitor: PcMonitor) = "${monitor.width} × ${monitor.height}"

internal fun pcMonitorValue(monitor: PcMonitor) =
    if (pcMonitorPortrait(monitor)) UiText(R.string.pcscreen_monitor_portrait, listOf(monitor.name)) else UiText(R.string.pcscreen_verbatim, listOf(monitor.name))

internal fun pcDisplaysValue(monitors: List<PcMonitor>, shown: List<String>) = when (shown.size) {
    0 -> null
    1 -> monitors.firstOrNull { it.id == shown[0] }?.let(::pcMonitorValue)
    monitors.size -> UiText(R.string.pcscreen_all_displays)
    else -> UiText(R.string.pcscreen_displays_of, listOf(shown.size, monitors.size))
}

@StringRes
internal fun pcModeHint(mode: PcInputMode) = when (mode) {
    PcInputMode.Trackpad -> R.string.pcscreen_mode_hint_trackpad
    PcInputMode.Touch -> R.string.pcscreen_mode_hint_touch
}

internal fun pcTypingValue(fullKeyboard: Boolean, typing: PcTyping) =
    UiText(R.string.pcscreen_typing_value, listOf(UiText(if (fullKeyboard) R.string.pcscreen_typing_full else R.string.pcscreen_typing_phone), UiText(typing.label)))

@StringRes
internal fun pcRouteLabel(away: Boolean) = if (away) R.string.route_away else R.string.route_wifi

internal enum class PcBackAction { HideKeyboard, CloseDrawer, OpenDrawer, Finish }

internal fun pcBackAction(keyboard: Boolean, drawer: Boolean, requested: Boolean) = when {
    keyboard -> PcBackAction.HideKeyboard
    drawer -> PcBackAction.CloseDrawer
    requested -> PcBackAction.OpenDrawer
    else -> PcBackAction.Finish
}

internal val PC_GESTURES_TRACKPAD = listOf(
    R.string.pcscreen_gesture_drag to R.string.pcscreen_result_moves_cursor,
    R.string.pcscreen_gesture_tap to R.string.pcscreen_result_left_click,
    R.string.pcscreen_gesture_two_finger_tap to R.string.pcscreen_result_right_click,
    R.string.pcscreen_gesture_three_finger_tap to R.string.pcscreen_result_middle_click,
    R.string.pcscreen_gesture_press_hold to R.string.pcscreen_result_click_drag,
    R.string.pcscreen_gesture_two_finger_drag to R.string.pcscreen_result_scroll,
    R.string.pcscreen_gesture_pinch to R.string.pcscreen_result_zoom,
    R.string.pcscreen_gesture_three_fingers to R.string.pcscreen_result_keyboard,
)

internal val PC_GESTURES_TOUCH = listOf(
    R.string.pcscreen_gesture_tap to R.string.pcscreen_result_click_there,
    R.string.pcscreen_gesture_drag to R.string.pcscreen_result_moves_view,
    R.string.pcscreen_gesture_two_finger_tap to R.string.pcscreen_result_right_click,
    R.string.pcscreen_gesture_three_finger_tap to R.string.pcscreen_result_middle_click,
    R.string.pcscreen_gesture_press_hold to R.string.pcscreen_result_click_drag,
    R.string.pcscreen_gesture_two_finger_drag to R.string.pcscreen_result_scroll,
    R.string.pcscreen_gesture_pinch to R.string.pcscreen_result_zoom,
    R.string.pcscreen_gesture_three_fingers to R.string.pcscreen_result_keyboard,
)

internal enum class PcCardIcon { Monitor, Lock }

internal class PcPreSessionCard(
    val icon: PcCardIcon,
    val title: UiText,
    val detail: UiText?,
    val busy: Boolean,
    val canRetry: Boolean,
    val warning: Boolean = false,
    val retryLabel: UiText = UiText(R.string.pcscreen_try_again),
)

internal fun pcPreSessionCard(pc: String, requested: Boolean, reconnecting: Boolean, enabled: Boolean?, hasMonitors: Boolean, line: UiText?): PcPreSessionCard? {
    val retry = enabled == true && hasMonitors
    return when {
        reconnecting -> null
        requested -> PcPreSessionCard(PcCardIcon.Monitor, UiText(R.string.pcscreen_connecting_to, listOf(pc)), null, busy = true, canRetry = false)
        enabled == false -> PcPreSessionCard(PcCardIcon.Monitor, UiText(R.string.pcscreen_off_on, listOf(pc)), UiText(R.string.pcscreen_allow_in_duet), busy = false, canRetry = false, warning = true)
        line == pcScreenReason("locked") -> PcPreSessionCard(PcCardIcon.Lock, UiText(R.string.pcscreen_is_locked, listOf(pc)), UiText(R.string.pcscreen_unlock_then_retry), busy = false, canRetry = retry, warning = true)
        line != null -> PcPreSessionCard(PcCardIcon.Monitor, line, UiText(R.string.pcscreen_retry_or_close), busy = false, canRetry = retry, warning = true)
        enabled == null || !hasMonitors -> PcPreSessionCard(PcCardIcon.Monitor, pcScreenReason("unavailable"), null, busy = false, canRetry = false, warning = true)
        else -> PcPreSessionCard(PcCardIcon.Monitor, UiText(R.string.pcscreen_view_pc, listOf(pc)), null, busy = false, canRetry = true, retryLabel = UiText(R.string.pcscreen_start))
    }
}

@StringRes
internal fun pcHintText(mode: PcInputMode) = when (mode) {
    PcInputMode.Trackpad -> R.string.pcscreen_hint_trackpad
    PcInputMode.Touch -> R.string.pcscreen_hint_touch
}

internal class PcStripKey(val label: String, val name: String)

internal val PC_STRIP_GROUPS: List<List<PcStripKey>> = listOf(
    listOf("Esc" to "escape", "Tab" to "tab", "Ctrl" to "ctrl", "Alt" to "alt", "Shift" to "shift", "Win" to "win"),
    listOf("←" to "left", "↑" to "up", "↓" to "down", "→" to "right", "Home" to "home", "End" to "end", "PgUp" to "pageup", "PgDn" to "pagedown"),
    listOf("Del" to "delete", "Ins" to "insert", "PrtSc" to "printscreen"),
    (1..12).map { "F$it" to "f$it" },
).map { group -> group.map { PcStripKey(it.first, it.second) } }

internal val PC_MODIFIER_KEYS = setOf("ctrl", "alt", "shift", "win")
