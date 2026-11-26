package com.projectgraphite.duet.feature.ring

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Intent
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.post
import kotlinx.serialization.json.JsonObject

class RingFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val ringer = Ringer(context) { ringing ->
        if (ringing) showRinging() else notifications.cancel(RING_ID)
        host.post(RingState(ringing))
    }

    override val messageTypes = setOf("ring", "stopRing")
    override val actions = setOf(STOP_RING)

    init {
        val manager = context.getSystemService(NotificationManager::class.java)
        manager.deleteNotificationChannel("ring")
        manager.createNotificationChannel(NotificationChannel(RING_CHANNEL, "Ringing", NotificationManager.IMPORTANCE_HIGH).apply { setSound(null, null) })
    }

    override fun stop() = ringer.stop()

    override fun connected(overBluetooth: Boolean) {
        host.post(RingState(ringer.ringing))
    }

    override fun receive(type: String, body: JsonObject) = if (type == "ring") ringer.start() else ringer.stop()

    override fun perform(intent: Intent) = ringer.stop()

    private fun showRinging() = notifications.show(
        RING_ID,
        NotificationCompat.Builder(context, RING_CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle("Your PC is ringing this phone")
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setGroup(RING_CHANNEL)
            .setOngoing(true)
            .setContentIntent(ActionReceiver.intent(context, STOP_RING))
            .setDeleteIntent(ActionReceiver.intent(context, STOP_RING))
            .addAction(0, "Stop", ActionReceiver.intent(context, STOP_RING))
            .build()
    )

    private companion object {
        const val STOP_RING = "com.projectgraphite.duet.STOP_RING"
        const val RING_ID = 3
        const val RING_CHANNEL = "ringing"
    }
}
