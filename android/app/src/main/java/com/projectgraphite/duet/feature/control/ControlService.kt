package com.projectgraphite.duet.feature.control

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.app.KeyguardManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.res.Resources
import android.graphics.PixelFormat
import android.graphics.Path
import android.graphics.Point
import android.hardware.display.DisplayManager
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.view.Display
import android.view.KeyEvent
import android.view.View
import android.view.WindowManager
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityWindowInfo
import android.util.Log
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.feature

class ControlService : AccessibilityService(), GestureSink {
    private val control by lazy { feature<ControlFeature>() }
    private val gestures = PointerGestures(this, SystemClock::uptimeMillis)
    private var stroke: GestureDescription.StrokeDescription? = null
    private var chipShown = false
    private var probing = false
    private var lastHint = 0L
    private val copyWords by lazy { listOf(android.R.string.copy, android.R.string.cut).map { Resources.getSystem().getString(it) }.toSet() }

    override fun onServiceConnected() {
        super.onServiceConnected()
        control.attached(this)
    }

    override fun onUnbind(intent: Intent?): Boolean {
        control.detached(this)
        return super.onUnbind(intent)
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        if (!control.copyWatching) {
            chipShown = false
            return
        }
        when (event?.eventType) {
            AccessibilityEvent.TYPE_VIEW_CLICKED, AccessibilityEvent.TYPE_NOTIFICATION_STATE_CHANGED ->
                if (copyAction(event)) noticed(if (event.eventType == AccessibilityEvent.TYPE_VIEW_CLICKED) "a Copy or Cut click" else "a toast")
            AccessibilityEvent.TYPE_WINDOWS_CHANGED -> {
                val shown = windows.any { window ->
                    window.type == AccessibilityWindowInfo.TYPE_SYSTEM && window.root?.findAccessibilityNodeInfosByViewId(CLIPBOARD_CHIP)?.isNotEmpty() == true
                }
                if (shown && !chipShown) noticed("the clipboard chip")
                chipShown = shown
            }
        }
    }

    private fun noticed(trigger: String) {
        val now = SystemClock.elapsedRealtime()
        if (now - lastHint < HINT_INTERVAL_MILLIS) return
        lastHint = now
        Log.i(LOG_TAG, "A copy was noticed from $trigger")
        control.copiedOnPhone(false)
    }

    private fun copyAction(event: AccessibilityEvent): Boolean {
        val source = event.source
        if (source?.viewIdResourceName in COPY_IDS) return true
        val children = (0 until (source?.childCount ?: 0)).mapNotNull { source?.getChild(it) }
        val labels = event.text + event.contentDescription + listOf(source?.text, source?.contentDescription) + children.flatMap { listOf(it.text, it.contentDescription) }
        return isCopyHint(event.eventType, event.className, labels, copyWords)
    }

    fun readClipboard(allowed: () -> Boolean, result: (ClipData?) -> Unit) {
        if (probing || getSystemService(KeyguardManager::class.java).isKeyguardLocked) return
        probing = true
        val windows = getSystemService(WindowManager::class.java)
        val probe = View(this)
        windows.addView(
            probe,
            WindowManager.LayoutParams(
                1, 1, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
                WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or WindowManager.LayoutParams.FLAG_ALT_FOCUSABLE_IM, PixelFormat.TRANSLUCENT,
            ),
        )
        probe.post {
            val clip = try {
                if (allowed()) getSystemService(ClipboardManager::class.java).primaryClip else null
            } finally {
                windows.removeViewImmediate(probe)
                probing = false
            }
            if (allowed()) result(clip)
        }
    }

    override fun onInterrupt() = Unit

    fun pointer(action: String, at: Spot) {
        val point = onScreen(at)
        when (action) {
            "down" -> gestures.down(point)
            "move" -> gestures.move(point)
            "up", "cancel" -> gestures.up(point)
        }
    }

    fun scroll(at: Spot, dx: Float, dy: Float) {
        val from = onScreen(at)
        val size = displaySize()
        val to = Spot(
            (from.x - dx * size.x * SCROLL_STEP).coerceIn(1f, size.x - 1f),
            (from.y + dy * size.y * SCROLL_STEP).coerceIn(1f, size.y - 1f),
        )
        gestures.swipe(from, to, SCROLL_MILLIS)
    }

    fun release() = gestures.release()

    override fun press(at: Spot, gesture: Int) = send(GestureDescription.StrokeDescription(Path().apply { moveTo(at.x, at.y) }, 0, 1, true), gesture)

    override fun drag(from: Spot, to: Spot, millis: Long, holding: Boolean, gesture: Int) = send(stroke!!.continueStroke(line(from, to), 0, millis, holding), gesture)

    override fun swipe(from: Spot, to: Spot, millis: Long, gesture: Int) = send(GestureDescription.StrokeDescription(line(from, to), 0, millis), gesture)

    fun key(key: String): Boolean {
        val edit = when (key) {
            "copy" -> android.R.id.copy
            "cut" -> android.R.id.cut
            "paste" -> android.R.id.paste
            else -> null
        }
        if (edit != null) return editText(edit)
        val global = when (key) {
            "back" -> GLOBAL_ACTION_BACK
            "home" -> GLOBAL_ACTION_HOME
            "recents" -> GLOBAL_ACTION_RECENTS
            "notifications" -> GLOBAL_ACTION_NOTIFICATIONS
            "lock" -> if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) GLOBAL_ACTION_LOCK_SCREEN else null
            else -> null
        }
        if (global != null) return performGlobalAction(global)
        val code = when (key) {
            "enter" -> KeyEvent.KEYCODE_ENTER
            "backspace" -> KeyEvent.KEYCODE_DEL
            "delete" -> KeyEvent.KEYCODE_FORWARD_DEL
            "tab" -> KeyEvent.KEYCODE_TAB
            "escape" -> KeyEvent.KEYCODE_ESCAPE
            "left" -> KeyEvent.KEYCODE_DPAD_LEFT
            "right" -> KeyEvent.KEYCODE_DPAD_RIGHT
            "up" -> KeyEvent.KEYCODE_DPAD_UP
            "down" -> KeyEvent.KEYCODE_DPAD_DOWN
            else -> return false
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            val connection = inputMethod?.currentInputConnection ?: return false
            connection.sendKeyEvent(KeyEvent(KeyEvent.ACTION_DOWN, code))
            connection.sendKeyEvent(KeyEvent(KeyEvent.ACTION_UP, code))
            return true
        }
        val field = focusedField() ?: return false
        return when (code) {
            KeyEvent.KEYCODE_ENTER -> Build.VERSION.SDK_INT >= Build.VERSION_CODES.R &&
                field.performAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.id)
            KeyEvent.KEYCODE_DEL -> setText(field, field.text?.toString().orEmpty().dropLast(1))
            else -> false
        }
    }

    private fun editText(id: Int): Boolean {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            val connection = inputMethod?.currentInputConnection ?: return false
            connection.performContextMenuAction(id)
            return true
        }
        val field = rootInActiveWindow?.findFocus(AccessibilityNodeInfo.FOCUS_INPUT) ?: return false
        return field.performAction(
            when (id) {
                android.R.id.copy -> AccessibilityNodeInfo.ACTION_COPY
                android.R.id.cut -> AccessibilityNodeInfo.ACTION_CUT
                else -> AccessibilityNodeInfo.ACTION_PASTE
            },
        )
    }

    fun text(value: String): Boolean {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            val connection = inputMethod?.currentInputConnection ?: return false
            connection.commitText(value, 1, null)
            return true
        }
        val field = focusedField() ?: return false
        return setText(field, field.text?.toString().orEmpty() + value)
    }

    private fun line(from: Spot, to: Spot) = Path().apply {
        moveTo(from.x, from.y)
        lineTo(to.x, to.y)
    }

    private fun send(next: GestureDescription.StrokeDescription, gesture: Int) {
        stroke = next
        if (!dispatchGesture(
                GestureDescription.Builder().addStroke(next).build(),
                object : GestureResultCallback() {
                    override fun onCompleted(gestureDescription: GestureDescription?) = gestures.completed(gesture)

                    override fun onCancelled(gestureDescription: GestureDescription?) = gestures.cancelled(gesture)
                },
                null,
            )
        ) {
            gestures.cancelled(gesture)
        }
    }

    private fun onScreen(at: Spot): Spot {
        val size = displaySize()
        return Spot((at.x * size.x).coerceIn(0f, size.x - 1f), (at.y * size.y).coerceIn(0f, size.y - 1f))
    }

    @Suppress("DEPRECATION")
    private fun displaySize() = Point().also(getSystemService(DisplayManager::class.java).getDisplay(Display.DEFAULT_DISPLAY)::getRealSize)

    private fun focusedField() = rootInActiveWindow?.findFocus(AccessibilityNodeInfo.FOCUS_INPUT)?.takeIf { it.isEditable }

    private fun setText(field: AccessibilityNodeInfo, text: String) = field.performAction(
        AccessibilityNodeInfo.ACTION_SET_TEXT,
        Bundle().apply { putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, text) },
    )

    private companion object {
        const val SCROLL_STEP = 0.1f
        const val SCROLL_MILLIS = 200L
        const val HINT_INTERVAL_MILLIS = 1_000L
        const val CLIPBOARD_CHIP = "com.android.systemui:id/clipboard_ui"
        val COPY_IDS = setOf("android:id/copy", "android:id/cut")
    }
}
