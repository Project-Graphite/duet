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
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickState
import com.projectgraphite.duet.ui.design.DuetIcons

import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonObject

class RingFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val phoneRinging = MutableStateFlow(false)
    private val pcRinging = MutableStateFlow(false)
    private val ringer = Ringer(context) { ringing ->
        if (ringing) showRinging() else notifications.cancel(RING_ID)
        phoneRinging.value = ringing
        host.post(RingState(ringing))
    }

    override val messageTypes = setOf("ring", "stopRing", "pcRingState")
    override val actions = setOf(STOP_RING, RING_PC)
    override val module = Module("find", "Find my device", DuetIcons.locate)
    override val quickActions = listOf(QuickAction("ring", "Ring PC") { ActionReceiver.intent(it, RING_PC) })

    override fun stop() = ringer.stop()

    override fun connected(route: RouteKind) {
        host.post(RingState(ringer.ringing))
    }

    override fun disconnected() {
        pcRinging.value = false
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "ring" -> ringer.start()
            "pcRingState" -> pcRinging.value = body.decode<PcRingState>().ringing
            else -> ringer.stop()
        }
    }

    override val home: Flow<FeatureHome> = combine(host.status, phoneRinging, pcRinging) { link, phone, pc ->
        val ring = { host.post(PcCommand(if (pc) "stopRingPc" else "ringPc")) }
        val lock = { host.post(PcCommand("lockPc")) }
        FeatureHome(
            card = FeatureCard(
                "Find my device",
                when {
                    phone -> "This phone is ringing"
                    pc -> "Ringing the PC"
                    link.state == LinkState.Connected -> "Ready"
                    else -> "Not connected"
                },
                if (phone || pc) Tone.Live else Tone.Calm,
                listOfNotNull(
                    if (phone) HomeAction("Stop ringing") { ringer.stop() } else null,
                    HomeAction(if (pc) "Stop ringing PC" else "Ring PC", link.unavailable, if (pc) null else "Ringing your PC") { ring() },
                    HomeAction("Lock PC", link.unavailable, "PC locked") { lock() },
                ),
            ),
            quick = listOf(
                Quick("Ring PC", DuetIcons.locate, if (pc) QuickState.On else QuickState.Off, link.unavailable) { ring() },
                Quick("Lock PC", DuetIcons.lock, unavailable = link.unavailable) { lock() },
            ),
        )
    }

    override fun perform(intent: Intent) {
        if (intent.action == RING_PC) host.post(PcCommand("ringPc")) else ringer.stop()
    }

    private fun showRinging() = notifications.show(
        RING_ID,
        NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Ringing))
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
        const val RING_PC = "com.projectgraphite.duet.RING_PC"
        const val RING_ID = 3
        const val RING_CHANNEL = "ringing"
    }
}
