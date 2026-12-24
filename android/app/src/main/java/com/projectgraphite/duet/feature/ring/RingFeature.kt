package com.projectgraphite.duet.feature.ring

import com.projectgraphite.duet.core.RouteKind
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Intent
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.json.JsonObject
import kotlinx.coroutines.flow.combine

class RingFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val _phoneRinging = MutableStateFlow(false)
    private val _pcRinging = MutableStateFlow(false)
    val phoneRinging: StateFlow<Boolean> = _phoneRinging.asStateFlow()
    val pcRinging: StateFlow<Boolean> = _pcRinging.asStateFlow()
    private val ringer = Ringer(context) { ringing, error ->
        if (ringing) showRinging() else notifications.cancel(RING_ID)
        _phoneRinging.value = ringing
        host.post(RingState(ringing, error))
    }

    override val messageTypes = setOf("ring", "stopRing", "pcRingState")
    override val actions = setOf(STOP_RING, RING_PC)
    override val quickActions = listOf(QuickAction("ring", context.getString(R.string.ring_pc)) { ActionReceiver.intent(it, RING_PC) })

    override fun stop() = ringer.stop()

    override fun connected(route: RouteKind) {
        host.post(RingState(ringer.ringing))
    }

    override fun disconnected() {
        _pcRinging.value = false
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "ring" -> ringer.start()
            "pcRingState" -> _pcRinging.value = body.decode<PcRingState>().ringing
            else -> ringer.stop()
        }
    }

    override val home: Flow<FeatureHome> = combine(host.status, pcRinging) { link, ringing ->
        val unavailable = link.unavailable?.resolve(context)
        FeatureHome(
            quick = listOf(
                Quick(context.getString(if (ringing) R.string.ring_stop else R.string.quick_ring), context.getString(if (ringing) R.string.ring_stop_pc else R.string.ring_pc), DuetIcons.locate, ringing, unavailable, run = ::ringPc),
                Quick(context.getString(R.string.quick_lock), context.getString(R.string.ring_lock_pc), DuetIcons.lock, unavailable = unavailable, done = context.getString(R.string.ring_pc_locked), run = ::lockPc),
            ),
        )
    }

    fun ringPc() {
        host.post(PcCommand(if (pcRinging.value) "stopRingPc" else "ringPc"))
    }

    private fun lockPc() {
        host.post(PcCommand("lockPc"))
    }

    fun stopRinging() = ringer.stop()

    override fun perform(intent: Intent) {
        if (intent.action == RING_PC) host.post(PcCommand("ringPc")) else ringer.stop()
    }

    private fun showRinging() = notifications.show(
        RING_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Ringing))
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setContentTitle(context.getString(R.string.ring_notification_title))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setGroup(RING_CHANNEL)
            .setOngoing(true)
            .setContentIntent(ActionReceiver.intent(context, STOP_RING))
            .setDeleteIntent(ActionReceiver.intent(context, STOP_RING))
            .addAction(0, context.getString(R.string.ring_stop), ActionReceiver.intent(context, STOP_RING))
            .build()
    )

    private companion object {
        const val STOP_RING = "com.projectgraphite.duet.STOP_RING"
        const val RING_PC = "com.projectgraphite.duet.RING_PC"
        const val RING_ID = 3
        const val RING_CHANNEL = "ringing"
    }
}
