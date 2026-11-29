package com.projectgraphite.duet.feature.control

import android.view.accessibility.AccessibilityEvent
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class CopyHintTest {
    private val words = setOf("Copy", "Cut")

    private fun click(vararg labels: String?) = isCopyHint(AccessibilityEvent.TYPE_VIEW_CLICKED, "android.widget.TextView", labels.toList(), words)

    @Test
    fun anExactWordIsAHint() = assertTrue(click("Copy"))

    @Test
    fun aWordInsideALongerLabelIsAHint() {
        assertTrue(click("Copy link"))
        assertTrue(click("Cut text now"))
    }

    @Test
    fun aWordInsideAnotherWordIsNotAHint() {
        assertFalse(click("Execute"))
        assertFalse(click("Copyright"))
        assertTrue(click("Copyright, Copy"))
    }

    @Test
    fun caseIsIgnored() {
        assertTrue(click("COPY"))
        assertTrue(click("cut"))
    }

    @Test
    fun aChildLabelAmongOthersIsAHint() = assertTrue(click(null, "Toolbar", "Copy"))

    @Test
    fun aToastIsAHintWhateverItSays() {
        assertTrue(isCopyHint(AccessibilityEvent.TYPE_NOTIFICATION_STATE_CHANGED, "android.widget.Toast\$TN", emptyList(), words))
        assertTrue(isCopyHint(AccessibilityEvent.TYPE_NOTIFICATION_STATE_CHANGED, "android.widget.Toast", listOf("Saved"), words))
    }

    @Test
    fun otherNotificationStateChangesAreNotHints() = assertFalse(isCopyHint(AccessibilityEvent.TYPE_NOTIFICATION_STATE_CHANGED, "android.app.Notification", listOf("Copy"), words))

    @Test
    fun unrelatedClicksAreNotHints() {
        assertFalse(click("Share", "Paste"))
        assertFalse(click(null, null))
        assertFalse(click())
    }

    @Test
    fun otherEventTypesAreNotHints() = assertFalse(isCopyHint(AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED, "android.widget.Toast", listOf("Copy"), words))
}
