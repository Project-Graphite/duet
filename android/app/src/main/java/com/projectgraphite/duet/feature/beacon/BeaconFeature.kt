package com.projectgraphite.duet.feature.beacon

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Handler
import android.widget.Toast
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.Block
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Extension
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.Heading
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.Note
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.TextEntry
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonObjectBuilder
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.util.concurrent.atomic.AtomicInteger

class BeaconFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val showPage = host.preferences.flag("beacon.page", false)
    private val notify = host.preferences.flag("beacon.notify", false)
    private val view = MutableStateFlow(NO_BEACON)
    private val pageOpen = MutableStateFlow(false)
    private val requests = AtomicInteger()
    @Volatile private var watching = false
    @Volatile private var notified = emptySet<String>()

    override val messageTypes = setOf("beacon", "beaconResult")
    override val actions = setOf(DECIDE)

    init {
        context.getSystemService(NotificationManager::class.java)
            .createNotificationChannel(NotificationChannel(CHANNEL, "Claude agents", NotificationManager.IMPORTANCE_HIGH))
    }

    override fun start(scope: CoroutineScope) {
        scope.launch { combine(pageOpen, notify.state, host.status) { open, wanted, link -> link.state == LinkState.Connected && (open || wanted) }.collect(::watch) }
    }

    override fun connected(overBluetooth: Boolean) {
        watching = false
        watch(pageOpen.value || notify.state.value)
    }

    override fun disconnected() {
        view.value = NO_BEACON
        clearNotifications()
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "beacon" -> parseBeacon(body).let {
                view.value = it
                if (notify.state.value) notifyPending(it) else clearNotifications()
            }
            "beaconResult" -> if ((body["ok"] as? JsonPrimitive)?.booleanOrNull == false) {
                val error = (body["error"] as? JsonPrimitive)?.content.orEmpty().take(120).filter { !it.isISOControl() }
                Handler(context.mainLooper).post { Toast.makeText(context, "Beacon: ${error.ifEmpty { "that didn't work" }}", Toast.LENGTH_SHORT).show() }
            }
        }
    }

    override fun perform(intent: Intent) {
        val id = intent.getStringExtra(EXTRA_ID) ?: return
        decide(id, intent.getStringExtra(EXTRA_DECISION) ?: return)
        notifications.cancel(id.hashCode())
    }

    override val home: Flow<FeatureHome> = combine(view, showPage.state, notify.state, host.status) { beacon, page, wanted, link ->
        FeatureHome(
            extension = if (beacon.offered) {
                Extension(
                    "Claude agents (Beacon)",
                    "This phone can read what the agents on your PC are doing, approve their requests and send them prompts. That is as powerful as sitting at your PC.",
                    listOf(LocalToggle("Show the Claude agents page", showPage), LocalToggle("Notify me when an agent needs me", notify)),
                )
            } else {
                null
            },
            pages = if (beacon.offered && page) listOf(Page(PAGE, "Claude agents", entry(beacon), blocks(beacon, link.state == LinkState.Connected)) { pageOpen.value = it }) else emptyList(),
        )
    }

    private fun entry(beacon: BeaconView) = when {
        !beacon.available -> "Not running"
        beacon.pending.isNotEmpty() -> "${beacon.pending.size} need you"
        else -> "${beacon.sessions.size} sessions"
    }

    private fun blocks(beacon: BeaconView, connected: Boolean): List<Block> = when {
        !connected -> listOf(Note("Connect to your PC to see its agents."))
        !beacon.available -> listOf(Note(if (beacon.reason == "not-installed") "Beacon isn't installed on your PC." else "Beacon isn't running on your PC."))
        else -> agents(beacon)
    }

    private fun agents(beacon: BeaconView) = buildList<Block> {
        if (beacon.pending.isNotEmpty()) add(Heading("Needs you"))
        beacon.pending.forEach { request ->
            val session = beacon.sessions.firstOrNull { it.id == request.sessionId }?.title.orEmpty()
            when (request.kind) {
                "question" -> request.questions.forEach { question ->
                    add(Item("Question", session, question.question, Tone.Waiting, question.options.map { option -> HomeAction(option, done = "Answered") { answer(request.id, question.question, option) } }))
                }
                "plan" -> add(Item("Plan", session, request.plan, Tone.Waiting, decisions(request.id)))
                else -> add(Item(request.tool.ifEmpty { "Tool" }, session, request.preview, Tone.Waiting, decisions(request.id)))
            }
        }
        if (beacon.sessions.isNotEmpty()) add(Heading("Sessions"))
        if (beacon.sessions.isEmpty()) add(Note("No agent sessions on your PC."))
        beacon.sessions.forEach { session ->
            add(Item(session.title.ifEmpty { session.project.ifEmpty { "Session" } }, session.state.replace('_', ' '), session.lastMessage, actions = listOf(HomeAction("Acknowledge", done = "Acknowledged") { post("beaconAck") { put("sessionId", DuetJson.parseToJsonElement(session.id)) } })))
            add(TextEntry("Reply to ${session.title.ifEmpty { "this session" }}", MAX_PROMPT) { prompt(session.id, it) })
        }
    }

    private fun decisions(id: String) = listOf(
        HomeAction("Allow", done = "Allowed") { decide(id, "allow") },
        HomeAction("Deny", done = "Denied") { decide(id, "deny") },
        HomeAction("Deny and stop", done = "Denied") { decide(id, "denyAndStop") },
    )

    private fun watch(on: Boolean) {
        if (on == watching) return
        watching = on
        post("beaconWatch") { put("on", on) }
    }

    private fun decide(id: String, decision: String) = post("beaconDecide") {
        put("request", requests.incrementAndGet())
        put("id", DuetJson.parseToJsonElement(id))
        put("decision", decision)
    }

    private fun answer(id: String, question: String, option: String) = post("beaconDecide") {
        put("request", requests.incrementAndGet())
        put("id", DuetJson.parseToJsonElement(id))
        put("decision", "answer")
        put("answers", buildJsonObject { put(question, option) })
    }

    private fun prompt(sessionId: String, text: String) = post("beaconPrompt") {
        put("request", requests.incrementAndGet())
        put("sessionId", DuetJson.parseToJsonElement(sessionId))
        put("text", text.take(MAX_PROMPT))
    }

    private fun post(type: String, fields: JsonObjectBuilder.() -> Unit) {
        host.send(DuetJson.encodeToString(JsonObject.serializer(), buildJsonObject { put("t", type); fields() }))
    }

    private fun notifyPending(beacon: BeaconView) {
        val current = beacon.pending.map { it.id }.toSet()
        (notified - current).forEach { notifications.cancel(it.hashCode()) }
        beacon.pending.filter { it.id !in notified }.forEach { request ->
            notifications.show(
                request.id.hashCode(),
                NotificationCompat.Builder(context, CHANNEL)
                    .setSmallIcon(R.drawable.ic_stat_duet)
                    .setContentTitle("An agent needs you")
                    .setContentText(
                        when (request.kind) {
                            "question" -> request.questions.firstOrNull()?.question.orEmpty()
                            "plan" -> "Has a plan for you to review"
                            else -> "Wants to use ${request.tool.ifEmpty { "a tool" }}"
                        }.take(200),
                    )
                    .setPriority(NotificationCompat.PRIORITY_HIGH)
                    .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
                    .setContentIntent(DuetNotifications.openPage(context, PAGE))
                    .setAutoCancel(true)
                    .apply {
                        if (request.kind != "question" && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                            addAction(NotificationCompat.Action.Builder(0, "Allow", decision(context, request.id, "allow")).setAuthenticationRequired(true).build())
                            addAction(NotificationCompat.Action.Builder(0, "Deny", decision(context, request.id, "deny")).setAuthenticationRequired(true).build())
                        }
                    }
                    .build(),
            )
        }
        notified = current
    }

    private fun clearNotifications() {
        notified.forEach { notifications.cancel(it.hashCode()) }
        notified = emptySet()
    }

    private fun decision(context: Context, id: String, decision: String): PendingIntent = PendingIntent.getBroadcast(
        context, "$id/$decision".hashCode(),
        Intent(context, ActionReceiver::class.java).setAction(DECIDE).putExtra(EXTRA_ID, id).putExtra(EXTRA_DECISION, decision),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
    )

    private companion object {
        const val CHANNEL = "agents"
        const val PAGE = "agents"
        const val DECIDE = "com.projectgraphite.duet.BEACON_DECIDE"
        const val EXTRA_ID = "id"
        const val EXTRA_DECISION = "decision"
        const val MAX_PROMPT = 8_000
    }
}
