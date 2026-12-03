package com.projectgraphite.duet.feature.pcscreen

internal class PcDrawerRows(val display: Boolean, val ctrlAltDel: Boolean, val awayLine: Boolean, val keyboardShortcut: Boolean)

internal fun pcDrawerRows(monitors: Int, elevated: Boolean, away: Boolean, mode: PcInputMode) =
    PcDrawerRows(monitors > 1, elevated, away, mode == PcInputMode.Trackpad)

internal fun pcMonitorPortrait(monitor: PcMonitor) = monitor.height > monitor.width

internal fun pcMonitorResolution(monitor: PcMonitor) = "${monitor.width} × ${monitor.height}"

internal fun pcMonitorValue(monitor: PcMonitor) = if (pcMonitorPortrait(monitor)) "${monitor.name} · Portrait" else monitor.name

internal fun pcDisplaysValue(monitors: List<PcMonitor>, shown: List<String>) = when (shown.size) {
    0 -> null
    1 -> monitors.firstOrNull { it.id == shown[0] }?.let(::pcMonitorValue)
    monitors.size -> "All displays"
    else -> "${shown.size} of ${monitors.size}"
}

internal fun pcModeHint(mode: PcInputMode) = when (mode) {
    PcInputMode.Trackpad -> "Swipe moves cursor · Tap clicks"
    PcInputMode.Touch -> "Tap clicks there · Drag moves the view"
}

internal fun pcRouteLabel(away: Boolean) = if (away) "Away" else "Wi-Fi"

internal enum class PcBackAction { HideKeyboard, CloseDrawer, OpenDrawer, Finish }

internal fun pcBackAction(keyboard: Boolean, drawer: Boolean, requested: Boolean) = when {
    keyboard -> PcBackAction.HideKeyboard
    drawer -> PcBackAction.CloseDrawer
    requested -> PcBackAction.OpenDrawer
    else -> PcBackAction.Finish
}

internal const val PC_SCREEN_NO_LOCK = "Set a screen lock on your phone to use PC screen."

internal val PC_GESTURES_TRACKPAD = listOf(
    "Drag" to "Moves the cursor",
    "Tap" to "Left click",
    "Two-finger tap" to "Right click",
    "Three-finger tap" to "Middle click",
    "Press and hold" to "Click and drag",
    "Two-finger drag" to "Scroll",
    "Pinch" to "Zoom",
    "Three fingers up or down" to "Show or hide the keyboard",
)

internal val PC_GESTURES_TOUCH = listOf(
    "Tap" to "Click there",
    "Drag" to "Moves the view",
    "Two-finger tap" to "Right click",
    "Three-finger tap" to "Middle click",
    "Press and hold" to "Click and drag",
    "Two-finger drag" to "Scroll",
    "Pinch" to "Zoom",
    "Three fingers up or down" to "Show or hide the keyboard",
)

internal enum class PcCardIcon { Shield, Monitor, Lock }

internal class PcPreSessionCard(
    val icon: PcCardIcon,
    val title: String,
    val detail: String?,
    val busy: Boolean,
    val canRetry: Boolean,
    val warning: Boolean = false,
    val retryLabel: String = "Try again",
)

internal fun pcPreSessionCard(pc: String, authorizing: Boolean, requested: Boolean, reconnecting: Boolean, enabled: Boolean?, hasMonitors: Boolean, line: String?): PcPreSessionCard? {
    val retry = enabled == true && hasMonitors
    return when {
        reconnecting -> null
        authorizing -> PcPreSessionCard(PcCardIcon.Shield, "Confirm your identity", "Unlocking $pc…", busy = false, canRetry = false)
        requested -> PcPreSessionCard(PcCardIcon.Monitor, "Connecting to $pc…", null, busy = true, canRetry = false)
        enabled == false -> PcPreSessionCard(PcCardIcon.Monitor, "PC screen is off on $pc", "Allow PC screen in Duet on your PC.", busy = false, canRetry = false, warning = true)
        line == PC_SCREEN_NO_LOCK -> PcPreSessionCard(PcCardIcon.Lock, "Set a phone screen lock", "PC screen needs a screen lock on this phone.", busy = false, canRetry = false, warning = true)
        line == pcScreenReason("declined") -> PcPreSessionCard(PcCardIcon.Lock, "Identity check declined", "Unlock with your screen lock to view $pc.", busy = false, canRetry = retry, warning = true)
        line == pcScreenReason("locked") -> PcPreSessionCard(PcCardIcon.Lock, "$pc is locked", "Unlock it, then try again.", busy = false, canRetry = retry, warning = true)
        line != null -> PcPreSessionCard(PcCardIcon.Monitor, line, "Try again, or close this screen.", busy = false, canRetry = retry, warning = true)
        enabled == null || !hasMonitors -> PcPreSessionCard(PcCardIcon.Monitor, pcScreenReason("unavailable"), null, busy = false, canRetry = false, warning = true)
        else -> PcPreSessionCard(PcCardIcon.Monitor, "View $pc", "Unlock with your screen lock to start.", busy = false, canRetry = true, retryLabel = "Start")
    }
}

internal fun pcHintText(mode: PcInputMode) = when (mode) {
    PcInputMode.Trackpad -> "Trackpad · Drag moves cursor · Tap clicks · 2-finger tap right-clicks · 3-finger ↑ opens keyboard"
    PcInputMode.Touch -> "Touch · Tap clicks there · Drag moves the view · 2-finger tap right-clicks · 2-finger drag scrolls"
}

internal class PcStripKey(val label: String, val name: String)

internal val PC_STRIP_GROUPS: List<List<PcStripKey>> = listOf(
    listOf("Esc" to "escape", "Tab" to "tab", "Ctrl" to "ctrl", "Alt" to "alt", "Shift" to "shift", "Win" to "win"),
    listOf("←" to "left", "↑" to "up", "↓" to "down", "→" to "right", "Home" to "home", "End" to "end", "PgUp" to "pageup", "PgDn" to "pagedown"),
    listOf("Del" to "delete", "Ins" to "insert", "PrtSc" to "printscreen"),
    (1..12).map { "F$it" to "f$it" },
).map { group -> group.map { PcStripKey(it.first, it.second) } }

internal val PC_MODIFIER_KEYS = setOf("ctrl", "alt", "shift", "win")
