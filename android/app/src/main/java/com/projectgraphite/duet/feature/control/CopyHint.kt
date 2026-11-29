package com.projectgraphite.duet.feature.control

import android.view.accessibility.AccessibilityEvent

fun isCopyHint(eventType: Int, className: CharSequence?, labels: List<CharSequence?>, words: Collection<String>) = when (eventType) {
    AccessibilityEvent.TYPE_VIEW_CLICKED -> labels.any { label -> label != null && words.any(label::hasWord) }
    AccessibilityEvent.TYPE_NOTIFICATION_STATE_CHANGED -> className?.contains("Toast") == true
    else -> false
}

private fun CharSequence.hasWord(word: String): Boolean {
    var at = indexOf(word, ignoreCase = true)
    while (at >= 0) {
        if (getOrNull(at - 1)?.isLetter() != true && getOrNull(at + word.length)?.isLetter() != true) return true
        at = indexOf(word, at + 1, ignoreCase = true)
    }
    return false
}
