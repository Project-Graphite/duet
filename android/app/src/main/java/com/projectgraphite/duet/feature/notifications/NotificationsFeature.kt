package com.projectgraphite.duet.feature.notifications

import android.app.Notification
import android.service.notification.StatusBarNotification
import androidx.compose.runtime.Composable
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeSlot
import com.projectgraphite.duet.core.post

class NotificationsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val mirrorNotifications = host.preferences.flag("mirrorNotifications", true)

    fun mirrorPosted(notification: StatusBarNotification) {
        if (!mirrorNotifications.state.value || notification.packageName == context.packageName) return
        val flags = notification.notification.flags
        if (notification.isOngoing || flags and Notification.FLAG_GROUP_SUMMARY != 0) return
        val extras = notification.notification.extras
        val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString().orEmpty()
        val text = (extras.getCharSequence(Notification.EXTRA_BIG_TEXT) ?: extras.getCharSequence(Notification.EXTRA_TEXT))?.toString().orEmpty()
        if (title.isBlank() && text.isBlank()) return
        val app = context.packageManager.let { pm ->
            runCatching { pm.getApplicationLabel(pm.getApplicationInfo(notification.packageName, 0)).toString() }.getOrDefault(notification.packageName)
        }
        host.post(NotificationPosted(notification.key, notification.packageName, app, title, text, notification.postTime))
    }

    fun mirrorRemoved(notification: StatusBarNotification) {
        if (mirrorNotifications.state.value && notification.packageName != context.packageName) host.post(NotificationRemoved(notification.key))
    }

    override fun homeRows(slot: HomeSlot, connected: Boolean, resumeCount: Int): List<@Composable () -> Unit> = when (slot) {
        HomeSlot.Setup -> listOf { NotificationAccessRow(resumeCount) }
        HomeSlot.Settings -> listOf { MirrorNotificationsRow(mirrorNotifications) }
        else -> emptyList()
    }
}
