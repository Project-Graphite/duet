package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.core.RouteKind
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Extension
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonObjectBuilder
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger

class Outcome(val busy: Boolean, val done: String? = null, val error: String? = null) {
    val settled get() = busy || done != null
}

class SessionDetail(val lastMessage: String, val steps: List<AgentStep>, val tasks: List<AgentTask>)

class BeaconFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val showPage = host.preferences.flag("beacon.page", false)
    private val notify = host.preferences.flag("beacon.notify", false)
    val offered = host.preferences.flag("beacon.offered", false)
    private val pageOpen = MutableStateFlow(false)
    private val requests = AtomicInteger()
    private val waiting = ConcurrentHashMap<Int, (BeaconResult) -> Unit>()
    private val drafts = ConcurrentHashMap<String, String>()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var watching = false
    @Volatile private var notified = emptySet<String>()
    @Volatile private var openSession: String? = null
    private val detailRequests = ConcurrentHashMap.newKeySet<String>()

    private val _view = MutableStateFlow(NO_BEACON)
    val view: StateFlow<BeaconView> = _view.asStateFlow()

    private val _outcomes = MutableStateFlow(emptyMap<String, Outcome>())
    val outcomes: StateFlow<Map<String, Outcome>> = _outcomes.asStateFlow()

    private val _details = MutableStateFlow(emptyMap<String, SessionDetail>())
    val details: StateFlow<Map<String, SessionDetail>> = _details.asStateFlow()

    val status = host.status

    override val messageTypes = setOf("beacon", "beaconResult")
    override val actions = setOf(DECIDE)


    override fun start(scope: CoroutineScope) {
        this.scope = scope
        Popups.offer(context, PopupKind.Agents, offered.state.value)
        scope.launch { combine(pageOpen, notify.state, host.status) { open, wanted, link -> link.state == LinkState.Connected && (open || wanted) }.collect(::watch) }
    }

    override fun stop() {
        scope = null
    }

    override fun connected(route: RouteKind) {
        watching = false
        watch(pageOpen.value || notify.state.value)
    }

    override fun disconnected() {
        _view.value = NO_BEACON
        _details.value = emptyMap()
        clearNotifications()
        waiting.keys.toList().forEach { number -> waiting.remove(number)?.invoke(BeaconResult(number, false, "offline", null, null)) }
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "beacon" -> parseBeacon(body).let { beacon ->
                _view.value = beacon
                if (beacon.offered != offered.state.value) {
                    offered.set(beacon.offered)
                    Popups.offer(context, PopupKind.Agents, beacon.offered)
                }
                val sessions = beacon.sessions.map { it.id }.toSet()
                _details.update { details -> details.filterKeys { it in sessions } }
                val pending = beacon.pending.map { it.id }.toSet()
                _outcomes.update { outcomes -> outcomes.filterKeys { it.startsWith(PROMPT) || it in pending } }
                if (notify.state.value) notifyPending(beacon) else clearNotifications()
                openSession?.takeIf { it in sessions }?.let(::askDetail)
            }
            "beaconResult" -> parseResult(body).let { result -> result.request?.let(waiting::remove)?.invoke(result) }
        }
    }

    override fun perform(intent: Intent) {
        val id = intent.getStringExtra(EXTRA_ID) ?: return
        val decision = intent.getStringExtra(EXTRA_DECISION) ?: return
        if (outcomes.value[id]?.settled == true) return
        val asking = notifications.shown(id.hashCode())
        act(id, context.getString(if (decision == "allow") R.string.beacon_done_allowed else R.string.beacon_done_denied), { error ->
            if (error == null) {
                notifications.cancel(id.hashCode())
            } else if (asking != null) {
                notified = notified + id
                notifications.show(id.hashCode(), NotificationCompat.Builder(context, asking).setContentText(error).build())
            }
        }) { put("decision", decision) }
    }

    override val home: Flow<FeatureHome> = combine(view, showPage.state) { beacon, page ->
        FeatureHome(
            extension = if (beacon.offered) {
                Extension(
                    context.getString(R.string.beacon_extension_title),
                    context.getString(R.string.beacon_extension_warning),
                    listOf(LocalToggle(context.getString(R.string.beacon_toggle_page), showPage), LocalToggle(context.getString(R.string.beacon_toggle_notify), notify)),
                )
            } else {
                null
            },
            widgets = if (beacon.offered && page) listOf(DashWidget("agents", context.getString(R.string.beacon_agents)) { AgentsWidget(this, it) }) else emptyList(),
            pages = if (beacon.offered && page) {
                listOf(Page(PAGE, context.getString(R.string.beacon_agents), entry(beacon), DuetIcons.sparkle, badge = beacon.pending.size, screen = { AgentsScreen(this, it) }) { pageOpen.value = it })
            } else {
                emptyList()
            },
        )
    }

    fun decide(id: String, decision: String, done: String) = act(id, done) {
        put("decision", decision)
    }

    fun answer(id: String, chosen: Map<String, String>) = act(id, context.getString(R.string.beacon_done_answered)) {
        put("decision", "answer")
        put("answers", buildJsonObject { chosen.forEach { (question, option) -> put(question, option) } })
    }

    fun prompt(sessionId: String, text: String) {
        _outcomes.update { it + (PROMPT + sessionId to Outcome(true)) }
        call("beaconPrompt", { result ->
            if (result.ok) drafts.remove(sessionId)
            _outcomes.update { it + (PROMPT + sessionId to if (result.ok) Outcome(false, context.getString(R.string.beacon_done_sent)) else Outcome(false, error = failure(result.error).resolve(context))) }
        }) {
            put("sessionId", DuetJson.parseToJsonElement(sessionId))
            put("text", text.take(MAX_PROMPT))
        }
    }

    fun acknowledge(sessionId: String) {
        post("beaconAck") { put("sessionId", DuetJson.parseToJsonElement(sessionId)) }
    }

    fun open(sessionId: String?) {
        openSession = sessionId
        sessionId?.let(::askDetail)
    }

    fun draft(sessionId: String) = drafts[sessionId].orEmpty()

    fun keep(sessionId: String, text: String) {
        if (text.isEmpty()) {
            drafts.remove(sessionId)
        } else if (drafts.put(sessionId, text) != text) {
            _outcomes.update { it - (PROMPT + sessionId) }
        }
    }

    fun promptOutcome(outcomes: Map<String, Outcome>, sessionId: String) = outcomes[PROMPT + sessionId]

    private fun entry(beacon: BeaconView) = when {
        !beacon.available -> context.getString(R.string.beacon_entry_not_running)
        beacon.pending.isNotEmpty() -> context.resources.getQuantityString(R.plurals.beacon_need_you, beacon.pending.size, beacon.pending.size)
        beacon.visibleSessions.isEmpty() -> context.getString(R.string.beacon_entry_none)
        else -> context.resources.getQuantityString(R.plurals.beacon_sessions, beacon.visibleSessions.size, beacon.visibleSessions.size)
    }

    private fun act(id: String, done: String, answered: (error: String?) -> Unit = {}, fields: JsonObjectBuilder.() -> Unit) {
        _outcomes.update { it + (id to Outcome(true)) }
        call("beaconDecide", { result ->
            val error = if (result.ok) null else failure(result.error).resolve(context)
            _outcomes.update { it + (id to Outcome(false, done.takeIf { error == null }, error)) }
            answered(error)
        }) {
            put("id", DuetJson.parseToJsonElement(id))
            fields()
        }
    }

    private fun askDetail(sessionId: String) {
        if (!detailRequests.add(sessionId)) return
        call("beaconDetail", { result ->
            detailRequests.remove(sessionId)
            if (result.ok && view.value.sessions.any { it.id == sessionId }) {
                _details.update { it + (sessionId to SessionDetail(result.lastMessage.orEmpty(), result.steps.orEmpty(), result.tasks)) }
            }
        }) { put("sessionId", DuetJson.parseToJsonElement(sessionId)) }
    }

    private fun call(type: String, done: (BeaconResult) -> Unit, fields: JsonObjectBuilder.() -> Unit) {
        val number = requests.incrementAndGet()
        waiting[number] = done
        if (!post(type) { put("request", number); fields() }) {
            waiting.remove(number)?.invoke(BeaconResult(number, false, "offline", null, null))
            return
        }
        scope?.launch {
            delay(RESULT_MILLIS)
            waiting.remove(number)?.invoke(BeaconResult(number, false, "timeout", null, null))
        }
    }

    private fun watch(on: Boolean) {
        if (on == watching) return
        watching = on
        post("beaconWatch") { put("on", on) }
    }

    private fun post(type: String, fields: JsonObjectBuilder.() -> Unit) =
        host.send(DuetJson.encodeToString(JsonObject.serializer(), buildJsonObject { put("t", type); fields() }))

    private fun notifyPending(beacon: BeaconView) {
        val current = beacon.unseenPending.map { it.id }.toSet()
        (notified - current).forEach { notifications.cancel(it.hashCode()) }
        beacon.unseenPending.filter { it.id !in notified }.forEach { request ->
            val session = beacon.sessions.firstOrNull { it.id == request.sessionId }
            notifications.show(
                request.id.hashCode(),
                NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Agents))
                    .setSmallIcon(R.drawable.ic_stat_duet)
                    .setContentTitle(context.getString(R.string.beacon_notification_title, session?.name?.ifEmpty { null } ?: context.getString(R.string.beacon_an_agent), ask(request).resolve(context).lowercase()))
                    .setContentText(gist(request).resolve(context))
                    .setPriority(NotificationCompat.PRIORITY_HIGH)
                    .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
                    .setGroup(CHANNEL)
                    .setContentIntent(DuetNotifications.openPage(context, request.sessionId?.let { "$PAGE/$it" } ?: PAGE))
                    .setAutoCancel(true)
                    .apply {
                        if (request.kind == "tool" && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                            addAction(NotificationCompat.Action.Builder(0, context.getString(R.string.beacon_action_allow), decision(context, request.id, "allow")).setAuthenticationRequired(true).build())
                            addAction(NotificationCompat.Action.Builder(0, context.getString(R.string.beacon_action_deny), decision(context, request.id, "deny")).setAuthenticationRequired(true).build())
                        }
                    }
                    .build(),
            )
        }
        notified = current
        if (current.isEmpty()) {
            notifications.cancel(SUMMARY_ID)
        } else {
            notifications.show(
                SUMMARY_ID,
                NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Agents))
                    .setSmallIcon(R.drawable.ic_stat_duet)
                    .setContentTitle(context.resources.getQuantityString(R.plurals.beacon_need_you, current.size, current.size))
                    .setGroup(CHANNEL)
                    .setGroupSummary(true)
                    .setSilent(true)
                    .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
                    .setContentIntent(DuetNotifications.openPage(context, PAGE))
                    .setAutoCancel(true)
                    .build(),
            )
        }
    }

    private fun clearNotifications() {
        notified.forEach { notifications.cancel(it.hashCode()) }
        notifications.cancel(SUMMARY_ID)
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
        const val PROMPT = "prompt:"
        const val DECIDE = "com.projectgraphite.duet.BEACON_DECIDE"
        const val EXTRA_ID = "id"
        const val EXTRA_DECISION = "decision"
        const val SUMMARY_ID = 1
        const val RESULT_MILLIS = 15_000L
    }
}
