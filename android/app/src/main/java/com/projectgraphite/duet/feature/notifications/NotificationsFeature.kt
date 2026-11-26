package com.projectgraphite.duet.feature.notifications

import android.app.Notification
import android.content.Intent
import android.provider.Settings
import android.service.notification.StatusBarNotification
import androidx.core.app.NotificationManagerCompat
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Setting
import com.projectgraphite.duet.core.post
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map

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

    override val home: Flow<FeatureHome> = mirrorNotifications.state.map { mirroring ->
        FeatureHome(
            card = FeatureCard(
                title = "Notifications",
                status = if (mirroring) "New notifications from this phone show up on your PC." else "Off. Your PC doesn't get this phone's notifications.",
                settings = listOf(Setting("Show notifications on PC", "Sends new notifications from this phone to your PC.", mirrorNotifications)),
            ),
            needs = if (mirroring) {
                listOf(
                    Need(
                        "Notification access",
                        "Lets Duet show this phone's notifications on your PC. Find Duet in the list and turn it on.",
                        granted = { NotificationManagerCompat.getEnabledListenerPackages(it).contains(it.packageName) },
                        open = { Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS) },
                    ),
                )
            } else {
                emptyList()
            },
        )
    }
}
