package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.core.RouteKind
import android.content.Intent
import androidx.annotation.StringRes
import androidx.core.app.RemoteInput
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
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
import kotlinx.coroutines.flow.filter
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
    private val notifications = AgentNotifications(context, this)
    private val notify = host.preferences.flag("beacon.tell", host.preferences.flag("beacon.notify", false).state.value || host.preferences.flag("beacon.finished", false).state.value)
    val offered = host.preferences.flag("beacon.offered", false)
    private val viewers = MutableStateFlow(0)
    private val requests = AtomicInteger()
    private val waiting = ConcurrentHashMap<Int, (BeaconResult) -> Unit>()
    private val drafts = ConcurrentHashMap<String, String>()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var watching = false
    @Volatile private var states = emptyMap<String, String>()
    private val outbox = AgentOutbox(context)
    @Volatile private var openSession: String? = null
    private val detailRequests = ConcurrentHashMap.newKeySet<String>()
    private val talkRequests = ConcurrentHashMap.newKeySet<String>()
    @Volatile private var detailed: Pair<String, Long?>? = null

    private val _view = MutableStateFlow(NO_BEACON)
    val view: StateFlow<BeaconView> = _view.asStateFlow()

    private val _outcomes = MutableStateFlow(emptyMap<String, Outcome>())
    val outcomes: StateFlow<Map<String, Outcome>> = _outcomes.asStateFlow()

    private val _details = MutableStateFlow(emptyMap<String, SessionDetail>())
    val details: StateFlow<Map<String, SessionDetail>> = _details.asStateFlow()

    private val _talks = MutableStateFlow(emptyMap<String, Talk>())
    val talks: StateFlow<Map<String, Talk>> = _talks.asStateFlow()

    val outgoing: StateFlow<List<Outgoing>> = outbox.messages

    val status = host.status

    override val messageTypes = setOf("beacon", "beaconResult")
    override val actions = setOf(DECIDE, REPLY)

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        Popups.offer(context, PopupKind.Agents, offered.state.value)
        scope.launch { combine(viewers, notify.state, outbox.messages) { _, _, _ -> watched() }.collect(::watch) }
        scope.launch { host.status.filter { it.state == LinkState.NotPaired }.collect { forget() } }
    }

    override fun stop() {
        scope = null
    }

    @Synchronized
    override fun connected(route: RouteKind) {
        watching = false
        watch(watched())
    }

    private fun watched() = viewers.value > 0 || notify.state.value || outbox.waiting().isNotEmpty()

    override fun disconnected() {
        _view.update { BeaconView(false, "off", it.sessions, emptyList()) }
        detailed = null
        notifications.clearPending()
        waiting.keys.toList().forEach { number -> waiting.remove(number)?.invoke(BeaconResult(number, false, "lost", null, null)) }
    }

    private fun watchPage(on: Boolean) {
        viewers.update { if (on) it + 1 else it - 1 }
        if (on) openSession?.let(::refresh)
        showPending()
    }

    private fun onScreen(sessionId: String?) = sessionId != null && sessionId == openSession && viewers.value > 0

    private fun showPending() {
        if (notify.state.value) notifications.showPending(view.value.unseenPending.filterNot { onScreen(it.sessionId) }, view.value.sessions) else notifications.clearPending()
    }

    private fun forget() {
        _view.value = NO_BEACON
        _details.value = emptyMap()
        _talks.value = emptyMap()
        drafts.clear()
        outbox.drop(outgoing.value)
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "beacon" -> parseBeacon(body).let { beacon ->
                if (beacon.offered != offered.state.value) {
                    offered.set(beacon.offered)
                    Popups.offer(context, PopupKind.Agents, beacon.offered)
                }
                if (beacon.available && "sessions" !in body) {
                    _view.update { BeaconView(true, null, it.sessions, emptyList()) }
                    return
                }
                _view.value = beacon
                val sessions = beacon.sessions.map { it.id }.toSet()
                _details.update { details -> details.filterKeys { it in sessions } }
                _talks.update { talks -> talks.filterKeys { it in sessions || it == openSession } }
                val pending = beacon.pending.map { it.id }.toSet()
                _outcomes.update { outcomes -> outcomes.filterKeys { it == START || it in pending } }
                showPending()
                if (beacon.available) announce(beacon)
                if (viewers.value > 0) openSession?.takeIf { it in sessions }?.let(::refresh)
                if (beacon.available) outbox.waiting().forEach(::deliver)
            }
            "beaconResult" -> parseResult(body).let { result -> result.request?.let(waiting::remove)?.invoke(result) }
        }
    }

    override fun perform(intent: Intent) {
        val id = intent.getStringExtra(EXTRA_ID) ?: return
        if (intent.action == REPLY) {
            val text = RemoteInput.getResultsFromIntent(intent)?.getCharSequence(EXTRA_ANSWER)?.toString().orEmpty()
            if (text.isNotBlank()) say(id, text)
            return
        }
        val decision = intent.getStringExtra(EXTRA_DECISION) ?: return
        if (outcomes.value[id]?.settled == true) return
        val asking = notifications.shown(id)
        val answered: (String?) -> Unit = { error ->
            if (error == null) notifications.answered(id) else if (asking != null) notifications.askAgain(id, asking, error)
        }
        val answer = intent.getStringExtra(EXTRA_ANSWER)
        if (answer != null) {
            val question = view.value.pending.firstOrNull { it.id == id }?.questions?.singleOrNull() ?: return
            answer(id, mapOf(question.question to answer), answered)
        } else {
            act(id, context.getString(if (decision == "allow") R.string.beacon_done_allowed else R.string.beacon_done_denied), answered) { put("decision", decision) }
        }
    }

    override val home: Flow<FeatureHome> = combine(view, offered.state) { beacon, offered ->
        if (!offered) return@combine FeatureHome()
        FeatureHome(
            toggles = listOf(LocalToggle(context.getString(R.string.beacon_toggle_notify), context.getString(R.string.beacon_toggle_notify_detail), notify)),
            pages = listOf(Page(PAGE, context.getString(R.string.beacon_agents), DuetIcons.sparkle, beacon.pending.size, ::watchPage) { AgentsScreen(this, it) }),
        )
    }

    fun decide(id: String, decision: String, done: String) = act(id, done) {
        put("decision", decision)
    }

    fun answer(id: String, chosen: Map<String, String>, answered: (error: String?) -> Unit = {}) = act(id, context.getString(R.string.beacon_done_answered), answered) {
        put("decision", "answer")
        put("answers", buildJsonObject { chosen.forEach { (question, option) -> put(question, option) } })
    }

    fun say(sessionId: String, text: String) {
        val message = outbox.add(sessionId, text.take(MAX_PROMPT))
        if (view.value.available) deliver(message) else notifications.replied(sessionId, context.getString(R.string.beacon_waits_for_pc))
    }

    fun retry(message: Outgoing) {
        outbox.update(message.id) { it.copy(delivery = Delivery.Waiting, error = null) }
        if (view.value.available) deliver(message)
    }

    fun discard(message: Outgoing) = outbox.remove(message.id)

    fun start(agent: String, folder: String, text: String) {
        _outcomes.update { it + (START to Outcome(true)) }
        call("beaconStart", { result ->
            val error = if (result.ok) null else failure(result.error).resolve(context)
            if (error == null) drafts.remove(START)
            _outcomes.update { it + (START to Outcome(false, context.getString(R.string.beacon_done_started).takeIf { error == null }, error)) }
        }) {
            put("agent", agent)
            put("folder", folder)
            put("text", text.take(MAX_PROMPT))
        }
    }

    fun startOutcome(outcomes: Map<String, Outcome>) = outcomes[START]

    fun forgetStart() = _outcomes.update { it - START }

    private fun deliver(message: Outgoing) {
        val session = view.value.sessions.firstOrNull { it.id == message.session }
        if (session?.takesMessages != true) {
            settle(message, Delivery.Failed, if (session == null) "unknown" else "prompt-unavailable")
            return
        }
        outbox.update(message.id) { it.copy(delivery = Delivery.Sending) }
        call(if (session.canPrompt || session.canMessage) "beaconPrompt" else "beaconContinue", { result ->
            when {
                result.ok -> settle(message, Delivery.Sent)
                result.error in NOT_YET -> {
                    outbox.update(message.id) { it.copy(delivery = Delivery.Waiting) }
                    notifications.replied(message.session, context.getString(R.string.beacon_waits_for_pc))
                }
                else -> settle(message, if (result.error in UNANSWERED) Delivery.Unsure else Delivery.Failed, result.error)
            }
        }) {
            put("sessionId", DuetJson.parseToJsonElement(message.session))
            put("text", message.text)
        }
    }

    private fun settle(message: Outgoing, delivery: Delivery, problem: String? = null) {
        val error = if (delivery == Delivery.Sent) null else failure(problem).resolve(context)
        outbox.update(message.id) { it.copy(delivery = delivery, error = error) }
        notifications.replied(message.session, error)
    }

    fun interrupt(sessionId: String, refused: () -> Unit) = tell("beaconInterrupt", sessionId, R.string.beacon_stopped, refused)

    fun showOnPc(sessionId: String) = tell("beaconShow", sessionId, R.string.beacon_shown_in_lattice)

    private fun tell(type: String, sessionId: String, @StringRes done: Int, refused: () -> Unit = {}) = call(type, { result ->
        host.feedback(if (result.ok) context.getString(done) else failure(result.error).resolve(context))
        if (!result.ok) refused()
    }) { put("sessionId", DuetJson.parseToJsonElement(sessionId)) }

    private fun announce(beacon: BeaconView) {
        val stopped = turnsEnded(states, beacon.sessions).filterNot { onScreen(it.id) }
        states = statesTold(states, beacon.sessions)
        notifications.withdrawEnded(beacon.sessions.filter { !it.quiet && it.state in STOPPED }.map { it.id }.toSet())
        if (notify.state.value) notifications.showEnded(stopped)
    }

    fun acknowledge(sessionId: String) {
        post("beaconAck") { put("sessionId", DuetJson.parseToJsonElement(sessionId)) }
    }

    fun open(sessionId: String) {
        openSession = sessionId
        detailed = null
        notifications.withdrawEnded(states.keys - sessionId)
        showPending()
        refresh(sessionId)
    }

    fun close(sessionId: String) {
        if (openSession != sessionId) return
        openSession = null
        showPending()
    }

    fun earlier(sessionId: String) {
        talks.value[sessionId]?.takeIf { it.start > 0 }?.let { talk -> askTalk(sessionId) { put("before", talk.start) } }
    }

    private fun refresh(sessionId: String) {
        val seen = sessionId to view.value.sessions.firstOrNull { it.id == sessionId }?.lastEventMs
        if (seen == detailed) return
        detailed = seen
        askDetail(sessionId)
        val end = talks.value[sessionId]?.end ?: 0
        askTalk(sessionId) { if (end > 0) put("after", end) }
    }

    fun draft(sessionId: String) = drafts[sessionId].orEmpty()

    fun keep(sessionId: String, text: String) {
        if (text.isEmpty()) {
            drafts.remove(sessionId)
        } else {
            drafts[sessionId] = text
        }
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

    private fun askTalk(sessionId: String, fields: JsonObjectBuilder.() -> Unit) {
        if (!talkRequests.add(sessionId)) {
            detailed = null
            return
        }
        call("beaconTalk", { result ->
            talkRequests.remove(sessionId)
            if (result.talk == null) {
                _talks.update { if (sessionId in it) it else it + (sessionId to NO_TALK) }
            } else {
                _talks.update { it + (sessionId to it[sessionId].with(result.talk)) }
                val sent = outgoing.value.filter { it.session == sessionId }
                outbox.drop(sent - undelivered(sent, _talks.value[sessionId]).toSet())
            }
            if (detailed == null && openSession == sessionId && result.ok) refresh(sessionId)
        }) {
            put("sessionId", DuetJson.parseToJsonElement(sessionId))
            fields()
        }
    }

    private fun call(type: String, done: (BeaconResult) -> Unit, fields: JsonObjectBuilder.() -> Unit) {
        val number = requests.incrementAndGet()
        waiting[number] = done
        if (!post(type) { put("request", number); fields() }) {
            waiting.remove(number)?.invoke(BeaconResult(number, false, "offline", null, null))
            return
        }
        scope?.launch {
            do delay(RESULT_MILLIS) while (host.status.value.switching)
            waiting.remove(number)?.invoke(BeaconResult(number, false, "timeout", null, null))
        }
    }

    @Synchronized
    private fun watch(on: Boolean) {
        if (on == watching) return
        watching = on
        post("beaconWatch") { put("on", on) }
    }

    private fun post(type: String, fields: JsonObjectBuilder.() -> Unit) =
        host.send(DuetJson.encodeToString(JsonObject.serializer(), buildJsonObject { put("t", type); fields() }))

    companion object {
        const val PAGE = "agents"
        const val START = "start"
        const val DECIDE = "com.projectgraphite.duet.BEACON_DECIDE"
        const val REPLY = "com.projectgraphite.duet.BEACON_REPLY"
        const val EXTRA_ID = "id"
        const val EXTRA_DECISION = "decision"
        const val EXTRA_ANSWER = "answer"
        private const val RESULT_MILLIS = 15_000L
        private val NOT_YET = setOf("offline", "not-running")
        private val UNANSWERED = setOf("timeout", "lost")
    }
}
