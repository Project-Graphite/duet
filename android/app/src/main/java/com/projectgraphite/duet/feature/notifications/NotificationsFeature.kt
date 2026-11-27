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
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.toggle
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonPrimitive

class NotificationsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val access = MutableStateFlow(hasAccess())

    override val settings = listOf(toggle(MIRROR, "Show the phone's notifications on the PC", Owner.Pc, true))

    override fun refresh() {
        access.value = hasAccess()
    }

    override fun connected(overBluetooth: Boolean) {
        host.preferences.takeLegacy("mirrorNotifications")?.let { if (!it) host.settings.change(MIRROR, JsonPrimitive(false)) }
    }

    fun mirrorPosted(notification: StatusBarNotification) {
        if (!host.settings.isOn(MIRROR) || notification.packageName == context.packageName) return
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
        if (host.settings.isOn(MIRROR) && notification.packageName != context.packageName) host.post(NotificationRemoved(notification.key))
    }

    override val home: Flow<FeatureHome> = combine(host.settings.on(MIRROR), host.status, access) { mirroring, link, allowed ->
        FeatureHome(
            card = FeatureCard(
                "Notifications",
                when {
                    !mirroring -> "Off"
                    !allowed -> "Needs access"
                    else -> "On"
                },
                when {
                    !mirroring -> Tone.Calm
                    !allowed -> Tone.Waiting
                    else -> Tone.Live
                },
                listOf(HomeAction(if (mirroring) "Turn off" else "Turn on", link.unavailable, if (mirroring) "Turned off" else "Turned on") { host.settings.change(MIRROR, JsonPrimitive(!mirroring)) }),
            ),
            needs = if (mirroring) {
                listOf(
                    Need(
                        "Notification access",
                        "Find Duet in the list and turn it on.",
                        granted = { NotificationManagerCompat.getEnabledListenerPackages(it).contains(it.packageName) },
                        open = { Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS) },
                    ),
                )
            } else {
                emptyList()
            },
        )
    }

    private fun hasAccess() = NotificationManagerCompat.getEnabledListenerPackages(context).contains(context.packageName)

    private companion object {
        const val MIRROR = "notifications.mirror"
    }
}
