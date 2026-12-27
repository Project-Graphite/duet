package com.projectgraphite.duet.core

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.link.PendingPairing

object DuetNotifications {
    const val LINK_ID = 1
    private const val PAIRING_ID = 2
    private const val OUTDATED_PC_ID = 5
    private const val CAPTURE_ID = 6
    private const val DISCLOSURE_ID = 7
    private const val CAPTURE_LOCKED_ID = 8
    const val PAGE = "com.projectgraphite.duet.PAGE"

    private const val LINK_CHANNEL = "link"
    private const val MAX_LINK_ACTIONS = 3

    fun createChannels(context: Context) {
        context.getSystemService(NotificationManager::class.java).createNotificationChannel(NotificationChannel(LINK_CHANNEL, context.getString(R.string.notif_channel_connection), NotificationManager.IMPORTANCE_LOW))
        Popups.create(context)
    }

    fun showCaptureRequest(context: Context, title: String, open: PendingIntent) = notify(
        context, CAPTURE_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(title)
            .setContentText(context.getString(R.string.notif_tap_to_allow))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setContentIntent(open)
            .setAutoCancel(true)
            .setTimeoutAfter(60_000)
            .build()
    )

    fun cancelCaptureRequest(context: Context) = withdraw(context, null, CAPTURE_ID)

    fun showCaptureLocked(context: Context) = notify(
        context, CAPTURE_LOCKED_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.notif_capture_locked_title))
            .setContentText(context.getString(R.string.notif_capture_locked_text))
            .setStyle(NotificationCompat.BigTextStyle().bigText(context.getString(R.string.notif_capture_locked_text)))
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setContentIntent(openPage(context, "handsfree"))
            .setAutoCancel(true)
            .build()
    )

    fun cancelCaptureLocked(context: Context) = withdraw(context, null, CAPTURE_LOCKED_ID)

    fun link(context: Context, status: LinkStatus, pcName: String?, ongoing: List<Ongoing>, quick: List<QuickAction>): Notification {
        val connected = status.state == LinkState.Connected && pcName != null
        val controls = if (connected) ongoing.firstNotNullOfOrNull { it.controls } else null
        val text = if (connected) (listOf(pcName) + ongoing.mapNotNull { it.describe(pcName) } + listOfNotNull(status.detail?.resolve(context))).joinToString(" · ") else status.detail?.resolve(context)
        val actions = buildList {
            if (connected) {
                ongoing.forEach { add(NotificationCompat.Action(0, it.stopLabel, ActionReceiver.intent(context, it.stopAction))) }
                if (controls != null && controls.actions.size <= MAX_LINK_ACTIONS - size) {
                    controls.actions.forEach { (label, action) -> add(NotificationCompat.Action(0, label, ActionReceiver.intent(context, action))) }
                }
                quick.forEach { add(NotificationCompat.Action(0, it.label, it.open(context))) }
                add(NotificationCompat.Action(0, context.getString(R.string.notif_action_disconnect), ActionReceiver.intent(context, ActionReceiver.DISCONNECT)))
            } else if (status.state == LinkState.Disconnected) {
                add(NotificationCompat.Action(0, context.getString(R.string.notif_action_connect), ActionReceiver.intent(context, ActionReceiver.CONNECT)))
            }
        }
        return NotificationCompat.Builder(context, LINK_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(status.label.resolve(context))
            .setContentText(text)
            .setContentIntent(controls?.let { openPage(context, it.page) } ?: openApp(context))
            .setOngoing(true)
            .setSilent(true)
            .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
            .apply {
                if (controls != null) setStyle(NotificationCompat.BigTextStyle().bigText(text))
                actions.take(MAX_LINK_ACTIONS).forEach(::addAction)
            }
            .build()
    }

    fun showStartRefused(context: Context) = notify(
        context, LINK_ID,
        NotificationCompat.Builder(context, LINK_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.notif_start_refused_title))
            .setContentText(context.getString(R.string.notif_start_refused_text))
            .setContentIntent(openApp(context))
            .setAutoCancel(true)
            .build()
    )

    fun showDisclosure(context: Context) = notify(
        context, DISCLOSURE_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.notif_disclosure_title))
            .setContentText(context.getString(R.string.notif_disclosure_text))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setContentIntent(openPage(context, "disclosure"))
            .setAutoCancel(true)
            .build()
    )

    fun cancelDisclosure(context: Context) = withdraw(context, null, DISCLOSURE_ID)

    fun openPage(context: Context, page: String): PendingIntent = PendingIntent.getActivity(
        context, page.hashCode(),
        Intent().setComponent(context.packageManager.getLaunchIntentForPackage(context.packageName)!!.component).putExtra(PAGE, page),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    )

    fun showPairing(context: Context, pairing: PendingPairing) = notify(
        context, PAIRING_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Pairing))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.notif_pair_title, pairing.pcName))
            .setContentText(context.getString(R.string.notif_pair_text, pairing.formattedCode))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setContentIntent(openApp(context))
            .setTimeoutAfter(60_000)
            .apply {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    addAction(NotificationCompat.Action.Builder(0, context.getString(R.string.notif_action_decline), ActionReceiver.intent(context, ActionReceiver.DECLINE_PAIRING)).setAuthenticationRequired(true).build())
                    addAction(NotificationCompat.Action.Builder(0, context.getString(R.string.notif_action_pair), ActionReceiver.intent(context, ActionReceiver.ACCEPT_PAIRING)).setAuthenticationRequired(true).build())
                }
            }
            .build()
    )

    fun cancelPairing(context: Context) = withdraw(context, null, PAIRING_ID)

    fun showOutdatedPc(context: Context, pcName: String) = notify(
        context, OUTDATED_PC_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Pairing))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.notif_outdated_title, pcName))
            .setContentText(context.getString(R.string.notif_outdated_text))
            .setAutoCancel(true)
            .build()
    )

    fun openApp(context: Context): PendingIntent = PendingIntent.getActivity(
        context, 0, Intent().setComponent(context.packageManager.getLaunchIntentForPackage(context.packageName)!!.component),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    )

    private fun notify(context: Context, id: Int, notification: Notification) = post(context, null, id, notification)
}

class FeatureNotifications(private val context: Context, owner: Feature) {
    private val tag = owner::class.java.name

    private fun tagged(item: String?) = if (item == null) tag else "$tag/$item"

    private fun active() = context.getSystemService(NotificationManager::class.java).activeNotifications.asSequence()

    fun show(id: Int, notification: Notification, item: String? = null) = post(context, tagged(item), id, notification)

    fun shown(id: Int, item: String? = null): Notification? = active().firstOrNull { it.tag == tagged(item) && it.id == id }?.notification

    fun items(id: Int): Set<String> = active().filter { it.id == id && it.tag.orEmpty().startsWith("$tag/") }.map { it.tag.removePrefix("$tag/") }.toSet()

    fun cancel(id: Int, item: String? = null) = withdraw(context, tagged(item), id)
}

private fun post(context: Context, tag: String?, id: Int, notification: Notification) {
    val manager = context.getSystemService(NotificationManager::class.java)
    if (manager.areNotificationsEnabled()) manager.notify(tag, id, notification)
}

private fun withdraw(context: Context, tag: String?, id: Int) = context.getSystemService(NotificationManager::class.java).cancel(tag, id)
