package com.projectgraphite.duet.feature.beacon

import android.app.Notification
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.RemoteInput
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.ui.design.plain

private val AT_WORK = setOf("working", "starting")
val STOPPED = setOf("done", "error", "stalled")

fun turnsEnded(before: Map<String, String>, sessions: List<AgentSession>): List<AgentSession> = sessions.filter { session ->
    session.state in STOPPED && !session.quiet && !session.background && before[session.id].let { it in AT_WORK || it?.startsWith("needs_") == true }
}

fun statesTold(before: Map<String, String>, sessions: List<AgentSession>): Map<String, String> = sessions.associate { session ->
    session.id to (before[session.id].takeIf { session.quiet && session.state in STOPPED } ?: session.state)
}

class AgentNotifications(private val context: Context, owner: Feature) {
    private val notifications = FeatureNotifications(context, owner)
    private var pending = emptySet<String>()
    private var ended = emptySet<String>()

    @Synchronized
    fun showPending(requests: List<AgentRequest>, sessions: List<AgentSession>) {
        val current = requests.map { it.id }.toSet()
        (pending - current).forEach { notifications.cancel(it.hashCode()) }
        requests.filter { it.id !in pending }.forEach { request -> notifications.show(request.id.hashCode(), asking(request, sessions.firstOrNull { it.id == request.sessionId })) }
        pending = current
        if (current.isEmpty()) {
            notifications.cancel(SUMMARY_ID)
        } else {
            notifications.show(
                SUMMARY_ID,
                base(null)
                    .setContentTitle(context.resources.getQuantityString(R.plurals.beacon_need_you, current.size, current.size))
                    .setGroupSummary(true)
                    .setSilent(true)
                    .build(),
            )
        }
    }

    @Synchronized
    fun showEnded(sessions: List<AgentSession>) = sessions.forEach { session ->
        ended = ended + session.id
        val words = session.error.takeIf { session.state == "error" && it.isNotEmpty() } ?: plain(session.lastMessage).trim()
        notifications.show(
            endedId(session.id),
            base(session.id)
                .setContentTitle(context.getString(
                    when (session.state) {
                        "error" -> R.string.beacon_notification_failed
                        "stalled" -> R.string.beacon_notification_stalled
                        else -> R.string.beacon_notification_finished
                    },
                    session.name.ifEmpty { context.getString(R.string.beacon_an_agent) },
                ))
                .setContentText(words.lineSequence().firstOrNull().orEmpty())
                .setStyle(NotificationCompat.BigTextStyle().bigText(words))
                .apply { if (session.takesMessages) addAction(reply(session.id)) }
                .build(),
        )
    }

    @Synchronized
    fun withdrawEnded(still: Set<String>) {
        (ended - still).forEach { notifications.cancel(endedId(it)) }
        ended = ended intersect still
    }

    @Synchronized
    fun clearPending() {
        pending.forEach { notifications.cancel(it.hashCode()) }
        notifications.cancel(SUMMARY_ID)
        pending = emptySet()
    }

    fun shown(requestId: String): Notification? = notifications.shown(requestId.hashCode())

    fun answered(requestId: String) = notifications.cancel(requestId.hashCode())

    @Synchronized
    fun askAgain(requestId: String, asking: Notification, error: String) {
        pending = pending + requestId
        notifications.show(requestId.hashCode(), NotificationCompat.Builder(context, asking).setContentText(error).build())
    }

    fun replied(sessionId: String, error: String?) {
        val shown = notifications.shown(endedId(sessionId)) ?: return
        if (error == null) notifications.cancel(endedId(sessionId))
        else notifications.show(endedId(sessionId), NotificationCompat.Builder(context, shown).setContentText(error).setStyle(null).setSilent(true).build())
    }

    private fun asking(request: AgentRequest, session: AgentSession?) = base(request.sessionId)
        .setContentTitle(context.getString(R.string.beacon_notification_title, session?.name?.ifEmpty { null } ?: context.getString(R.string.beacon_an_agent), ask(request).resolve(context).lowercase()))
        .setContentText(gist(request).resolve(context))
        .setStyle(NotificationCompat.BigTextStyle().bigText(if (request.kind == "tool") request.preview else gist(request).resolve(context)))
        .apply {
            if (Build.VERSION.SDK_INT < Build.VERSION_CODES.S) return@apply
            if (request.kind == "tool") {
                addAction(locked(context.getString(R.string.beacon_action_allow), decision(request.id, "allow")))
                addAction(locked(context.getString(R.string.beacon_action_deny), decision(request.id, "deny")))
            }
            request.questions.singleOrNull()?.takeIf { request.kind == "question" && !it.multi && it.options.size <= ANSWERS }?.options?.forEach { option ->
                addAction(locked(plain(option), intent("${request.id}/answer/$option", BeaconFeature.DECIDE) {
                    putExtra(BeaconFeature.EXTRA_ID, request.id).putExtra(BeaconFeature.EXTRA_DECISION, "answer").putExtra(BeaconFeature.EXTRA_ANSWER, option)
                }))
            }
        }
        .build()

    private fun base(sessionId: String?) = NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Agents))
        .setSmallIcon(R.drawable.ic_stat_duet)
        .setPriority(NotificationCompat.PRIORITY_HIGH)
        .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
        .setGroup(GROUP)
        .setContentIntent(DuetNotifications.openPage(context, sessionId?.let { "${BeaconFeature.PAGE}/$it" } ?: BeaconFeature.PAGE))
        .setAutoCancel(true)

    private fun locked(label: String, intent: PendingIntent) = NotificationCompat.Action.Builder(0, label, intent).setAuthenticationRequired(true).build()

    private fun reply(sessionId: String) = NotificationCompat.Action.Builder(
        0,
        context.getString(R.string.beacon_action_reply),
        intent("$sessionId/reply", BeaconFeature.REPLY, if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) PendingIntent.FLAG_MUTABLE else 0) { putExtra(BeaconFeature.EXTRA_ID, sessionId) },
    ).addRemoteInput(RemoteInput.Builder(BeaconFeature.EXTRA_ANSWER).setLabel(context.getString(R.string.beacon_message_hint)).build()).setAuthenticationRequired(true).build()

    private fun decision(id: String, decision: String) = intent("$id/$decision", BeaconFeature.DECIDE) { putExtra(BeaconFeature.EXTRA_ID, id).putExtra(BeaconFeature.EXTRA_DECISION, decision) }

    private fun intent(key: String, action: String, mutability: Int = PendingIntent.FLAG_IMMUTABLE, extras: Intent.() -> Intent): PendingIntent =
        PendingIntent.getBroadcast(context, key.hashCode(), Intent(context, ActionReceiver::class.java).setAction(action).extras(), mutability or PendingIntent.FLAG_UPDATE_CURRENT)

    private fun endedId(sessionId: String) = "ended/$sessionId".hashCode()

    private companion object {
        const val GROUP = "agents"
        const val SUMMARY_ID = 1
        const val ANSWERS = 3
    }
}
