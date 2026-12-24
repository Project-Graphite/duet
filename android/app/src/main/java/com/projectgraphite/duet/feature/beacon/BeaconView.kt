package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.ui.design.plain
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.R
import androidx.annotation.StringRes
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.longOrNull

class AgentSession(
    val id: String,
    val title: String,
    val project: String,
    val branch: String,
    val state: String,
    val activity: String,
    val lastMessage: String,
    val lastEventMs: Long?,
    val provider: String,
    val model: String,
    val canPrompt: Boolean,
    val dismissed: Boolean,
    val tasksCreated: Long?,
    val tasksCompleted: Long?,
    val inView: Boolean,
    val canContinue: Boolean = false,
    val background: Boolean = false,
    val error: String = "",
    val canMessage: Boolean = false,
    val canStop: Boolean = false,
    val canShow: Boolean = false,
    val atPc: Boolean = false,
) {
    val quiet: Boolean get() = inView || atPc
    val takesMessages: Boolean get() = canPrompt || canContinue || canMessage
    val name: String get() = title.ifEmpty { project }
    val taskProgress: Pair<Long, Long>? get() = tasksCreated?.let { total -> tasksCompleted?.let { it.coerceAtMost(total) to total } }
    val providerName: String? get() = when (provider) {
        "external" -> id.takeIf { it.startsWith("\"agent:") }?.removePrefix("\"agent:")?.substringBefore(':')?.ifEmpty { null }
        else -> agentName(provider)
    }
}

fun agentName(provider: String) = when (provider) {
    "claude" -> "Claude Code"
    "codex" -> "Codex"
    "antigravity" -> "Antigravity"
    "copilot" -> "GitHub Copilot"
    else -> provider
}

class AgentQuestion(val question: String, val options: List<String>, val multi: Boolean)

class AgentRequest(
    val id: String,
    val sessionId: String?,
    val kind: String,
    val tool: String,
    val preview: String,
    val questions: List<AgentQuestion>,
    val plan: String,
    val createdMs: Long?,
)

class AgentStep(val kind: String, val label: String, val status: String, val durationMs: Long?)
class AgentTask(val subject: String, val done: Boolean)

class AgentFolder(val path: String) {
    val name: String get() = path.trimEnd('\\', '/').substringAfterLast('\\').substringAfterLast('/').ifEmpty { path }
}

class LimitWindow(val name: String, val used: Int, val resetsMs: Long?)

class AgentLimit(val name: String, val windows: List<LimitWindow>)

class BeaconView(
    val available: Boolean,
    val reason: String?,
    val sessions: List<AgentSession>,
    val pending: List<AgentRequest>,
    val agents: List<String> = emptyList(),
    val folders: List<AgentFolder> = emptyList(),
    val lattice: Boolean = false,
    val limits: List<AgentLimit> = emptyList(),
) {
    val canStart: Boolean get() = agents.isNotEmpty() && folders.isNotEmpty()
    val offered: Boolean get() = available || (reason != null && reason != "off")
    val visibleSessions = sessions.filterNot { it.dismissed }
    val unseenPending = pending.filterNot { request -> sessions.any { it.quiet && it.id == request.sessionId } }
}

class BeaconResult(val request: Int?, val ok: Boolean, val error: String?, val lastMessage: String?, val steps: List<AgentStep>?, val tasks: List<AgentTask> = emptyList(), val talk: Talk? = null)

enum class AgentTone { Attention, Working, Calm, Done, Error }

internal enum class SessionSection(@StringRes val title: Int) {
    Attention(R.string.beacon_needs_you), Working(R.string.beacon_state_working), Finished(R.string.beacon_section_finished), Earlier(R.string.beacon_section_earlier)
}

internal fun BeaconView.sessionSections(): Map<SessionSection, List<AgentSession>> {
    val requestSessions = pending.mapNotNull { it.sessionId }.toSet()
    return visibleSessions.filterNot { it.id in requestSessions }.sortedByDescending { it.lastEventMs }.groupBy { session ->
        when (session.state) {
            "working", "starting" -> SessionSection.Working
            "done" -> SessionSection.Finished
            else -> if (session.state.startsWith("needs_") || session.state == "error" || session.state == "stalled") SessionSection.Attention else SessionSection.Earlier
        }
    }
}

internal fun BeaconView.busy(): List<AgentSession> = sessionSections().let { it[SessionSection.Attention].orEmpty() + it[SessionSection.Working].orEmpty() }

val NO_BEACON = BeaconView(false, "off", emptyList(), emptyList())

fun parseBeacon(body: JsonObject): BeaconView = BeaconView(
    available = (body["available"] as? JsonPrimitive)?.booleanOrNull == true,
    reason = body.text("reason", 40).ifEmpty { null },
    sessions = body.objects("sessions", MAX_SESSIONS).mapNotNull { session ->
        val provider = session.text("provider", 32).ifEmpty { "claude" }
        val state = session.text("state", 40)
        AgentSession(
            id = session.id("id") ?: return@mapNotNull null,
            title = session.text("title", 120),
            project = session.text("project", 120),
            branch = session.text("branch", 120),
            state = state,
            activity = session.text("activity", 300),
            lastMessage = session.text("lastMessage", MAX_MESSAGE, keepTabs = true),
            lastEventMs = session.number("lastEventMs")?.takeIf { it > 0 },
            provider = provider,
            model = session.text("model", 120),
            canPrompt = provider == "claude" && ((session["canPrompt"] as? JsonPrimitive)?.booleanOrNull ?: (state != "ended")),
            dismissed = (session["dismissed"] as? JsonPrimitive)?.booleanOrNull == true,
            tasksCreated = session.number("tasksCreated")?.takeIf { it > 0 },
            tasksCompleted = session.number("tasksCompleted")?.takeIf { it >= 0 },
            inView = (session["inView"] as? JsonPrimitive)?.booleanOrNull == true,
            canContinue = (session["canContinue"] as? JsonPrimitive)?.booleanOrNull == true,
            background = (session["background"] as? JsonPrimitive)?.booleanOrNull == true,
            error = session.text("error", 500),
            canMessage = (session["canMessage"] as? JsonPrimitive)?.booleanOrNull == true,
            canStop = (session["canStop"] as? JsonPrimitive)?.booleanOrNull == true,
            canShow = (session["canShow"] as? JsonPrimitive)?.booleanOrNull == true,
            atPc = (session["atPc"] as? JsonPrimitive)?.booleanOrNull == true,
        )
    },
    pending = body.objects("pending", MAX_REQUESTS).mapNotNull { request ->
        AgentRequest(
            id = request.id("id") ?: return@mapNotNull null,
            sessionId = request.id("sessionId"),
            kind = request.text("kind", 20),
            tool = request.text("tool", 120),
            preview = request.text("preview", 4_000),
            questions = request.objects("questions", MAX_QUESTIONS).map { question ->
                AgentQuestion(
                    question.text("question", 500),
                    (question["options"] as? JsonArray).orEmpty().take(MAX_OPTIONS).map { clean(it, 200) }.filter { it.isNotEmpty() },
                    (question["multi"] as? JsonPrimitive)?.booleanOrNull == true,
                )
            },
            plan = request.text("plan", 16_000, keepTabs = true),
            createdMs = request.number("createdMs")?.takeIf { it > 0 },
        )
    },
    agents = (body["agents"] as? JsonArray).orEmpty().map { clean(it, 32) }.filter { it.isNotEmpty() },
    folders = (body["folders"] as? JsonArray).orEmpty().map { clean(it, 400) }.filter { it.isNotEmpty() }.map(::AgentFolder),
    lattice = (body["lattice"] as? JsonPrimitive)?.booleanOrNull == true,
    limits = body.objects("limits", MAX_LIMITS).map { limit ->
        AgentLimit(limit.text("name", 120), limit.objects("windows", MAX_LIMITS).mapNotNull { window ->
            window.number("used")?.let { used -> LimitWindow(window.text("name", 60), used.coerceIn(0, 100).toInt(), window.number("resets")?.takeIf { it > 0 }) }
        })
    }.filter { it.windows.isNotEmpty() },
)

fun parseResult(body: JsonObject): BeaconResult = BeaconResult(
    request = body.number("request")?.toInt(),
    ok = (body["ok"] as? JsonPrimitive)?.booleanOrNull == true,
    error = body.text("error", 120).ifEmpty { null },
    lastMessage = body["lastMessage"]?.let { clean(it, MAX_MESSAGE, keepTabs = true) },
    steps = (body["steps"] as? JsonArray)?.takeLast(MAX_STEPS)?.filterIsInstance<JsonObject>()?.map { step ->
        AgentStep(step.text("kind", 20), step.text("label", 300), step.text("status", 20), step.number("durationMs"))
    },
    tasks = body.objects("tasks", MAX_STEPS).mapNotNull { task ->
        task.text("subject", 240).takeIf { it.isNotBlank() }?.let { AgentTask(it, (task["done"] as? JsonPrimitive)?.booleanOrNull == true) }
    },
    talk = (body["entries"] as? JsonArray)?.let { entries ->
        Talk(
            entries.filterIsInstance<JsonObject>().mapNotNull { entry -> entry.number("id")?.let { TalkEntry(it, entry.text("role", 10), entry.text("text", MAX_SAID, keepTabs = true), entry.number("at")) } },
            body.number("start") ?: 0,
            body.number("end") ?: 0,
            (body["fresh"] as? JsonPrimitive)?.booleanOrNull == true,
        )
    },
)

fun stateWords(state: String): UiText = when (state) {
    "needs_permission" -> UiText(R.string.beacon_ask_permission)
    "needs_answer" -> UiText(R.string.beacon_ask_question)
    "needs_plan_approval" -> UiText(R.string.beacon_ask_plan)
    "needs_mcp_input" -> UiText(R.string.beacon_state_needs_input)
    "working" -> UiText(R.string.beacon_state_working)
    "starting" -> UiText(R.string.beacon_state_starting)
    "idle" -> UiText(R.string.beacon_state_idle)
    "done" -> UiText(R.string.beacon_state_done)
    "error" -> UiText(R.string.beacon_state_error)
    "stalled" -> UiText(R.string.beacon_state_stalled)
    "ended" -> UiText(R.string.beacon_state_ended)
    else -> UiText(R.string.beacon_verbatim, listOf(state.replace('_', ' ').replaceFirstChar { it.uppercase() }))
}
fun stateTone(state: String): AgentTone = when {
    state.startsWith("needs_") || state == "stalled" -> AgentTone.Attention
    state == "working" || state == "starting" -> AgentTone.Working
    state == "done" -> AgentTone.Done
    state == "error" -> AgentTone.Error
    else -> AgentTone.Calm
}

fun canAcknowledge(state: String) = state == "done" || state == "error" || state == "stalled"

fun ask(request: AgentRequest): UiText = when (request.kind) {
    "question" -> UiText(R.string.beacon_ask_question)
    "plan" -> UiText(R.string.beacon_ask_plan)
    else -> UiText(R.string.beacon_ask_permission)
}

fun gist(request: AgentRequest): UiText = when (request.kind) {
    "question" -> UiText(R.string.beacon_verbatim, listOf(plain(request.questions.firstOrNull()?.question.orEmpty()).trim().take(GIST)))
    "plan" -> UiText(R.string.beacon_verbatim, listOf(plain(request.plan).lineSequence().firstOrNull { it.isNotBlank() }.orEmpty().trim().take(GIST)))
    else -> {
        val preview = request.preview.lineSequence().firstOrNull().orEmpty().take(GIST)
        if (request.tool.isEmpty()) UiText(R.string.beacon_gist_unnamed_tool, listOf(preview)) else UiText(R.string.beacon_gist_tool, listOf(request.tool, preview))
    }
}

fun duration(millis: Long): UiText = when {
    millis < 10_000 -> UiText(R.string.beacon_duration_seconds_tenths, listOf(millis / 1000.0))
    millis < 60_000 -> UiText(R.string.beacon_duration_seconds, listOf(millis / 1000))
    millis < 3_600_000 -> UiText(R.string.beacon_duration_minutes, listOf(millis / 60_000, millis / 1000 % 60))
    else -> UiText(R.string.beacon_duration_hours, listOf(millis / 3_600_000, millis / 60_000 % 60))
}

fun ago(eventMs: Long, nowMs: Long): UiText {
    val seconds = ((nowMs - eventMs) / 1000).coerceAtLeast(0)
    return when {
        seconds < 60 -> UiText(R.string.beacon_ago_now)
        seconds < 3_600 -> UiText(R.string.beacon_ago_minutes, listOf(seconds / 60))
        seconds < 86_400 -> UiText(R.string.beacon_ago_hours, listOf(seconds / 3_600))
        else -> UiText(R.string.beacon_ago_days, listOf(seconds / 86_400))
    }
}

fun failure(error: String?): UiText = when (error) {
    "off" -> UiText(R.string.beacon_failure_off)
    "not-installed" -> UiText(R.string.beacon_failure_not_installed)
    "not-running" -> UiText(R.string.beacon_failure_not_running)
    "needs-update" -> UiText(R.string.beacon_needs_update_hint)
    "unknown" -> UiText(R.string.beacon_failure_unknown)
    "invalid" -> UiText(R.string.beacon_failure_invalid)
    "not-allowed" -> UiText(R.string.beacon_failure_not_allowed)
    "prompt-unavailable" -> UiText(R.string.beacon_failure_prompt_unavailable)
    "offline" -> UiText(R.string.beacon_failure_offline)
    "timeout" -> UiText(R.string.beacon_failure_timeout)
    "lost" -> UiText(R.string.beacon_failure_lost)
    "not-started" -> UiText(R.string.beacon_failure_not_started)
    "no-folder" -> UiText(R.string.beacon_failure_no_folder)
    "not-working" -> UiText(R.string.beacon_failure_not_working)
    null -> UiText(R.string.beacon_failure_generic)
    else -> UiText(R.string.beacon_verbatim, listOf(error))
}
fun answers(questions: List<AgentQuestion>, picks: Map<Int, Set<String>>): Map<String, String>? =
    questions.withIndex().associate { (index, question) ->
        question.question to question.options.filter { it in picks[index].orEmpty() }.joinToString(", ")
    }.takeIf { chosen -> chosen.values.none { it.isEmpty() } }

private fun JsonObject.text(key: String, max: Int, keepTabs: Boolean = false) = this[key]?.let { clean(it, max, keepTabs) }.orEmpty()

private fun JsonObject.number(key: String) = (this[key] as? JsonPrimitive)?.takeIf { !it.isString }?.longOrNull

private fun JsonObject.id(key: String) = (this[key] as? JsonPrimitive)?.takeIf { it.content.length <= 256 }?.toString()

private fun JsonObject.objects(key: String, max: Int) = (this[key] as? JsonArray).orEmpty().take(max).filterIsInstance<JsonObject>()

private fun clean(value: JsonElement, max: Int, keepTabs: Boolean = false) = ((value as? JsonPrimitive)?.takeIf { it.isString }?.content ?: "")
    .take(max)
    .filter { it == '\n' || (keepTabs && it == '\t') || !it.isISOControl() }

const val MAX_PROMPT = 8_000
private const val MAX_SESSIONS = 50
private const val MAX_REQUESTS = 50
private const val MAX_QUESTIONS = 8
private const val MAX_OPTIONS = 12
private const val MAX_MESSAGE = 2_000
private const val MAX_SAID = 16_384
private const val MAX_STEPS = 100
private const val MAX_LIMITS = 8
private const val GIST = 160
