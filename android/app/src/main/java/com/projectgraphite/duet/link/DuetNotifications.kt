package com.projectgraphite.duet.link

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.MainActivity

object DuetNotifications {
    const val LINK_ID = 1
    private const val PAIRING_ID = 2
    private const val RING_ID = 3
    private const val FILE_ID = 4
    private const val OUTDATED_PC_ID = 5

    private const val LINK_CHANNEL = "link"
    private const val PAIRING_CHANNEL = "pairing"
    private const val RING_CHANNEL = "ringing"
    private const val FILES_CHANNEL = "files"

    fun createChannels(context: Context) {
        val manager = context.getSystemService(NotificationManager::class.java)
        manager.deleteNotificationChannel("ring")
        manager.createNotificationChannels(
            listOf(
                NotificationChannel(LINK_CHANNEL, "Connection", NotificationManager.IMPORTANCE_LOW),
                NotificationChannel(PAIRING_CHANNEL, "Pairing requests", NotificationManager.IMPORTANCE_HIGH),
                NotificationChannel(RING_CHANNEL, "Ringing", NotificationManager.IMPORTANCE_HIGH).apply { setSound(null, null) },
                NotificationChannel(FILES_CHANNEL, "Received files", NotificationManager.IMPORTANCE_DEFAULT),
            )
        )
    }

    fun link(context: Context, pcName: String?, stream: StreamStatus, disconnected: Boolean, overBluetooth: Boolean): Notification {
        val text = when {
            disconnected -> "Disconnected. Tap Connect when you want your PC back"
            pcName == null -> "Waiting for your PC"
            stream.mode == "audio" && stream.via == "bluetooth" -> "Playing audio on $pcName over Bluetooth"
            stream.mode == "audio" -> "Playing audio on $pcName"
            stream.mode == "screen" -> "Mirroring screen to $pcName"
            stream.mode == "connecting" -> "Connecting to $pcName…"
            overBluetooth -> "Connected to $pcName over Bluetooth"
            else -> "Connected to $pcName"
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
                if (stream.mode != "idle") addAction(0, "Stop streaming", ActionReceiver.intent(context, ActionReceiver.STOP_STREAM))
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

    fun cancelPairing(context: Context) = cancel(context, PAIRING_ID)

    fun showOutdatedPc(context: Context, pcName: String) = notify(
        context, OUTDATED_PC_ID,
        NotificationCompat.Builder(context, PAIRING_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Update Duet on $pcName")
            .setContentText("That PC runs an older Duet that can't pair with this phone.")
            .setAutoCancel(true)
            .build()
    )

    fun showRinging(context: Context) = notify(
        context, RING_ID,
        NotificationCompat.Builder(context, RING_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Your PC is ringing this phone")
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setGroup(RING_CHANNEL)
            .setOngoing(true)
            .setContentIntent(ActionReceiver.intent(context, ActionReceiver.STOP_RING))
            .setDeleteIntent(ActionReceiver.intent(context, ActionReceiver.STOP_RING))
            .addAction(0, "Stop", ActionReceiver.intent(context, ActionReceiver.STOP_RING))
            .build()
    )

    fun cancelRinging(context: Context) = cancel(context, RING_ID)

    fun showReceived(context: Context, file: SavedFile) = notify(
        context, FILE_ID,
        NotificationCompat.Builder(context, FILES_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Received ${file.name}")
            .setContentText("Saved to Downloads/Duet")
            .setAutoCancel(true)
            .apply { file.uri?.let { setContentIntent(view(context, it)) } }
            .build(),
        file.uri?.toString() ?: file.name,
    )

    private fun openApp(context: Context) = PendingIntent.getActivity(
        context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    )

    private fun view(context: Context, uri: Uri) = PendingIntent.getActivity(
        context, 1, Intent(Intent.ACTION_VIEW, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    )

    private fun notify(context: Context, id: Int, notification: Notification, tag: String? = null) {
        val manager = context.getSystemService(NotificationManager::class.java)
        if (manager.areNotificationsEnabled()) manager.notify(tag, id, notification)
    }

    private fun cancel(context: Context, id: Int) = context.getSystemService(NotificationManager::class.java).cancel(id)
}
