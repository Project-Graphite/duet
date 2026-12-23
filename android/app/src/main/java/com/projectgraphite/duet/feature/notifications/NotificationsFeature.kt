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
import java.time.LocalTime
import java.util.concurrent.ConcurrentHashMap
import android.content.Intent
import android.provider.Settings
import android.service.notification.StatusBarNotification
import androidx.core.app.NotificationManagerCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.toggle
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.int

class NotificationsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val access = MutableStateFlow(hasAccess())
    private val shown = ConcurrentHashMap<String, Notification>()
    private val iconsSent = ConcurrentHashMap.newKeySet<String>()
    private val filter = context.getSharedPreferences("notifications", Context.MODE_PRIVATE)
    @Volatile private var muted: Set<String> = filter.getStringSet(MUTED, emptySet()).orEmpty()
    private val _keywords = MutableStateFlow(parseKeywords(filter.getString(KEYWORDS, "").orEmpty()))
    val keywords: StateFlow<List<String>> = _keywords.asStateFlow()
    @Volatile var listener: NotificationListenerService? = null

    override val messageTypes = setOf("notificationAction", "notificationDismiss", "notificationApps")

    override val module = Module("notifications", context.getString(R.string.notifications_title))

    val accessNeed = Need(
        context.getString(R.string.notifications_need_title),
        context.getString(R.string.notifications_need_why),
        granted = { NotificationManagerCompat.getEnabledListenerPackages(it).contains(it.packageName) },
        open = { Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS) },
    )

    override val settings = listOf(
        toggle(MIRROR, context.getString(R.string.notifications_mirror), Owner.Pc, true),
        toggle(QUIET, context.getString(R.string.notifications_quiet), Owner.Phone, false, phoneOnly = true),
        hours(QUIET_FROM, context.getString(R.string.notifications_quiet_start), 22),
        hours(QUIET_TO, context.getString(R.string.notifications_quiet_end), 7),
    )

    fun setKeywords(raw: String) {
        val parsed = parseKeywords(raw)
        filter.edit { putString(KEYWORDS, parsed.joinToString(",")) }
        _keywords.value = parsed
    }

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
                mirrorCurrent()
            }
        }
    }

    private fun mirrorCurrent() {
        if (!host.settings.isOn(MIRROR) || quietNow()) return
        val current = listener?.activeNotifications ?: return
        host.post(CurrentNotifications(current.sortedByDescending { it.postTime }.asSequence().mapNotNull(::mirrored).take(MAX_CURRENT).toList()))
    }

    fun mirrorPosted(notification: StatusBarNotification) {
        if (host.settings.isOn(MIRROR) && !quietNow()) mirrored(notification)?.let { host.post(it) }
    }

    private fun mirrored(notification: StatusBarNotification): NotificationPosted? {
        if (notification.packageName == context.packageName || notification.packageName in muted) return null
        val flags = notification.notification.flags
        if (notification.isOngoing || flags and Notification.FLAG_GROUP_SUMMARY != 0) return null
        val extras = notification.notification.extras
        val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString().orEmpty().take(MAX_TITLE)
        val text = (extras.getCharSequence(Notification.EXTRA_BIG_TEXT) ?: extras.getCharSequence(Notification.EXTRA_TEXT))?.toString().orEmpty().take(MAX_TEXT)
        if (title.isBlank() && text.isBlank() || mentionsKeyword(_keywords.value, title, text)) return null
        val app = context.packageManager.let { pm ->
            runCatching { pm.getApplicationLabel(pm.getApplicationInfo(notification.packageName, 0)).toString() }.getOrDefault(notification.packageName)
        }.take(MAX_APP)
        if (!host.savingData && iconsSent.add(notification.packageName)) iconOf(notification.packageName)?.let { host.post(AppIcon(notification.packageName, it)) }
        if (shown.size >= MAX_SHOWN) shown.keys.firstOrNull()?.let(shown::remove)
        shown[notification.key] = notification.notification
        val buttons = notification.notification.actions.orEmpty().take(MAX_BUTTONS).mapIndexed { index, action ->
            NotificationButton(index.toString(), action.title?.toString().orEmpty().take(MAX_BUTTON_TITLE), !action.remoteInputs.isNullOrEmpty())
        }
        val conversation = notification.notification.category == Notification.CATEGORY_MESSAGE || extras.containsKey(Notification.EXTRA_MESSAGES)
        return NotificationPosted(notification.key, notification.packageName, app, title, text, notification.postTime, buttons, conversation = conversation)
    }

    fun mirrorRemoved(notification: StatusBarNotification) {
        shown.remove(notification.key)
        if (host.settings.isOn(MIRROR) && notification.packageName != context.packageName && notification.packageName !in muted) host.post(NotificationRemoved(notification.key))
    }

    override val home: Flow<FeatureHome> = combine(host.settings.on(MIRROR), access) { mirroring, allowed ->
        FeatureHome(
            card = FeatureCard(
                context.getString(R.string.notifications_title),
                context.getString(
                    when {
                        !mirroring -> R.string.notifications_off
                        !allowed -> R.string.notifications_needs_access
                        else -> R.string.notifications_on
                    },
                ),
                when {
                    !mirroring -> Tone.Calm
                    !allowed -> Tone.Waiting
                    else -> Tone.Live
                },
            ),
            needs = if (mirroring) listOf(accessNeed) else emptyList(),
        )
    }

    private fun quietNow(): Boolean {
        if (!host.settings.isOn(QUIET)) return false
        val now = LocalTime.now()
        return inQuietHours(now.hour * 60 + now.minute, host.settings.value(QUIET_FROM).int, host.settings.value(QUIET_TO).int)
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
        fun hours(id: String, label: String, default: Int) = SharedSetting(id, label, Owner.Phone, JsonPrimitive(default), (0..23).map { choice(it, "%02d:00".format(it)) }, phoneOnly = true)

        const val MIRROR = "notifications.mirror"
        const val MUTED = "muted"
        const val KEYWORDS = "keywords"
        const val QUIET = "notifications.quiet"
        const val QUIET_FROM = "notifications.quietFrom"
        const val QUIET_TO = "notifications.quietTo"
        const val MAX_TITLE = 512
        const val MAX_TEXT = 4_096
        const val MAX_APP = 200
        const val MAX_APPS = 500
        const val MAX_SHOWN = 200
        const val MAX_CURRENT = 50
        const val MAX_BUTTONS = 3
        const val MAX_BUTTON_TITLE = 40
        const val MAX_REPLY = 2_000
        const val ICON_PIXELS = 96
        const val MAX_ICON_BYTES = 32 * 1024
    }
}
