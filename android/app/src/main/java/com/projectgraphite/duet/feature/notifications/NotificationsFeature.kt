package com.projectgraphite.duet.feature.notifications

import android.app.Notification
import android.app.PendingIntent
import android.app.RemoteInput
import android.content.Context
import android.graphics.Bitmap
import android.os.Bundle
import android.service.notification.NotificationListenerService
import android.util.Base64
import android.util.Log
import androidx.core.content.edit
import androidx.core.graphics.drawable.toBitmap
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.serialization.json.JsonObject
import java.io.ByteArrayOutputStream
import java.util.concurrent.ConcurrentHashMap
import android.content.Intent
import android.provider.Settings
import android.service.notification.StatusBarNotification
import androidx.core.app.NotificationManagerCompat
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.toggle
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonPrimitive

class NotificationsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val access = MutableStateFlow(hasAccess())
    private val shown = ConcurrentHashMap<String, Notification>()
    private val iconsSent = ConcurrentHashMap.newKeySet<String>()
    private val filter = context.getSharedPreferences("notifications", Context.MODE_PRIVATE)
    @Volatile private var muted: Set<String> = filter.getStringSet(MUTED, emptySet()).orEmpty()
    @Volatile var listener: NotificationListenerService? = null

    override val messageTypes = setOf("notificationAction", "notificationDismiss", "notificationApps")

    override val module = Module("notifications", "Notifications", DuetIcons.bell)

    override val settings = listOf(toggle(MIRROR, "Show the phone's notifications on the PC", Owner.Pc, true))

    override fun refresh() {
        access.value = hasAccess()
    }

    override fun connected(route: RouteKind) {
        host.preferences.takeLegacy("mirrorNotifications")?.let { if (!it) host.settings.change(MIRROR, JsonPrimitive(false)) }
        iconsSent.clear()
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "notificationAction" -> act(body.decode())
            "notificationDismiss" -> body.decode<NotificationDismiss>().key.takeIf(shown::containsKey)?.let { listener?.cancelNotification(it) }
            "notificationApps" -> {
                muted = body.decode<NotificationApps>().apps.filterValues { it == "off" }.keys.take(MAX_APPS).toSet()
                filter.edit { putStringSet(MUTED, muted) }
            }
        }
    }

    fun mirrorPosted(notification: StatusBarNotification) {
        if (!host.settings.isOn(MIRROR) || notification.packageName == context.packageName || notification.packageName in muted) return
        val flags = notification.notification.flags
        if (notification.isOngoing || flags and Notification.FLAG_GROUP_SUMMARY != 0) return
        val extras = notification.notification.extras
        val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString().orEmpty().take(MAX_TITLE)
        val text = (extras.getCharSequence(Notification.EXTRA_BIG_TEXT) ?: extras.getCharSequence(Notification.EXTRA_TEXT))?.toString().orEmpty().take(MAX_TEXT)
        if (title.isBlank() && text.isBlank()) return
        val app = context.packageManager.let { pm ->
            runCatching { pm.getApplicationLabel(pm.getApplicationInfo(notification.packageName, 0)).toString() }.getOrDefault(notification.packageName)
        }.take(MAX_APP)
        if (iconsSent.add(notification.packageName)) iconOf(notification.packageName)?.let { host.post(AppIcon(notification.packageName, it)) }
        if (shown.size >= MAX_SHOWN) shown.keys.firstOrNull()?.let(shown::remove)
        shown[notification.key] = notification.notification
        val buttons = notification.notification.actions.orEmpty().take(MAX_BUTTONS).mapIndexed { index, action ->
            NotificationButton(index.toString(), action.title?.toString().orEmpty().take(MAX_BUTTON_TITLE), !action.remoteInputs.isNullOrEmpty())
        }
        val conversation = notification.notification.category == Notification.CATEGORY_MESSAGE || extras.containsKey(Notification.EXTRA_MESSAGES)
        host.post(NotificationPosted(notification.key, notification.packageName, app, title, text, notification.postTime, buttons, conversation = conversation))
    }

    fun mirrorRemoved(notification: StatusBarNotification) {
        shown.remove(notification.key)
        if (host.settings.isOn(MIRROR) && notification.packageName != context.packageName && notification.packageName !in muted) host.post(NotificationRemoved(notification.key))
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

    private fun act(request: NotificationAction) {
        val action = shown[request.key]?.actions?.getOrNull(request.action.toIntOrNull() ?: return) ?: return
        val inputs = action.remoteInputs
        try {
            if (inputs.isNullOrEmpty()) {
                action.actionIntent.send()
            } else {
                val text = request.text?.take(MAX_REPLY)?.takeIf { it.isNotBlank() } ?: return
                val reply = Intent()
                RemoteInput.addResultsToIntent(inputs, reply, Bundle().apply { inputs.forEach { putCharSequence(it.resultKey, text) } })
                action.actionIntent.send(context, 0, reply)
            }
        } catch (gone: PendingIntent.CanceledException) {
            Log.i(LOG_TAG, "A notification action was no longer available")
        }
    }

    private fun iconOf(packageName: String): String? {
        val bitmap = runCatching { context.packageManager.getApplicationIcon(packageName).toBitmap(ICON_PIXELS, ICON_PIXELS) }.getOrNull() ?: return null
        val png = ByteArrayOutputStream().also { bitmap.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray()
        return png.takeIf { it.size <= MAX_ICON_BYTES }?.let { Base64.encodeToString(it, Base64.NO_WRAP) }
    }

    private fun hasAccess() = NotificationManagerCompat.getEnabledListenerPackages(context).contains(context.packageName)

    private companion object {
        const val MIRROR = "notifications.mirror"
        const val MUTED = "muted"
        const val MAX_TITLE = 512
        const val MAX_TEXT = 4_096
        const val MAX_APP = 200
        const val MAX_APPS = 500
        const val MAX_SHOWN = 200
        const val MAX_BUTTONS = 3
        const val MAX_BUTTON_TITLE = 40
        const val MAX_REPLY = 2_000
        const val ICON_PIXELS = 96
        const val MAX_ICON_BYTES = 32 * 1024
    }
}
