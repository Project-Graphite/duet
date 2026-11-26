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

    private const val LINK_CHANNEL = "link"
    private const val PAIRING_CHANNEL = "pairing"
    private const val CAPTURE_CHANNEL = "capture"

    fun createChannels(context: Context) {
        context.getSystemService(NotificationManager::class.java).createNotificationChannels(
            listOf(
                NotificationChannel(LINK_CHANNEL, "Connection", NotificationManager.IMPORTANCE_LOW),
                NotificationChannel(PAIRING_CHANNEL, "Pairing requests", NotificationManager.IMPORTANCE_HIGH),
                NotificationChannel(CAPTURE_CHANNEL, "Screen and audio requests", NotificationManager.IMPORTANCE_HIGH),
            )
        )
    }

    fun showCaptureRequest(context: Context, title: String, open: PendingIntent) = notify(
        context, CAPTURE_ID,
        NotificationCompat.Builder(context, CAPTURE_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(title)
            .setContentText("Tap to allow")
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setContentIntent(open)
            .setAutoCancel(true)
            .setTimeoutAfter(60_000)
            .build()
    )

    fun cancelCaptureRequest(context: Context) = withdraw(context, null, CAPTURE_ID)

    fun link(context: Context, pcName: String?, ongoing: List<Ongoing>, disconnected: Boolean, overBluetooth: Boolean): Notification {
        val text = when {
            disconnected -> "Disconnected. Tap Connect when you want your PC back"
            pcName == null -> "Waiting for your PC"
            else -> ongoing.mapNotNull { it.describe(pcName) }.takeIf { it.isNotEmpty() }?.joinToString(" · ")
                ?: if (overBluetooth) "Connected to $pcName over Bluetooth" else "Connected to $pcName"
        }
        return NotificationCompat.Builder(context, LINK_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Duet")
            .setContentText(text)
            .setContentIntent(openApp(context))
            .setOngoing(true)
            .setSilent(true)
            .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
            .apply {
                ongoing.take(3).forEach { addAction(0, it.stopLabel, ActionReceiver.intent(context, it.stopAction)) }
                if (disconnected) addAction(0, "Connect", ActionReceiver.intent(context, ActionReceiver.CONNECT))
                else addAction(0, "Disconnect", ActionReceiver.intent(context, ActionReceiver.DISCONNECT))
            }
            .build()
    }

    fun showPairing(context: Context, pairing: PendingPairing) = notify(
        context, PAIRING_ID,
        NotificationCompat.Builder(context, PAIRING_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Pair with ${pairing.pcName}?")
            .setContentText("Check that your PC shows ${pairing.formattedCode}")
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setContentIntent(openApp(context))
            .setTimeoutAfter(60_000)
            .apply {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                    addAction(NotificationCompat.Action.Builder(0, "Decline", ActionReceiver.intent(context, ActionReceiver.DECLINE_PAIRING)).setAuthenticationRequired(true).build())
                    addAction(NotificationCompat.Action.Builder(0, "Pair", ActionReceiver.intent(context, ActionReceiver.ACCEPT_PAIRING)).setAuthenticationRequired(true).build())
                }
            }
            .build()
    )

    fun cancelPairing(context: Context) = withdraw(context, null, PAIRING_ID)

    fun showOutdatedPc(context: Context, pcName: String) = notify(
        context, OUTDATED_PC_ID,
        NotificationCompat.Builder(context, PAIRING_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Update Duet on $pcName")
            .setContentText("That PC runs an older Duet that can't pair with this phone.")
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

    fun show(id: Int, notification: Notification, item: String? = null) = post(context, if (item == null) tag else "$tag/$item", id, notification)

    fun cancel(id: Int) = withdraw(context, tag, id)
}

private fun post(context: Context, tag: String?, id: Int, notification: Notification) {
    val manager = context.getSystemService(NotificationManager::class.java)
    if (manager.areNotificationsEnabled()) manager.notify(tag, id, notification)
}

private fun withdraw(context: Context, tag: String?, id: Int) = context.getSystemService(NotificationManager::class.java).cancel(tag, id)
