package com.projectgraphite.duet.feature.beacon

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
) {
    val name: String get() = title.ifEmpty { project.ifEmpty { "Session" } }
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

class BeaconView(val available: Boolean, val reason: String?, val sessions: List<AgentSession>, val pending: List<AgentRequest>) {
    val offered: Boolean get() = available || (reason != null && reason != "off")
}

class BeaconResult(val request: Int?, val ok: Boolean, val error: String?, val lastMessage: String?, val steps: List<AgentStep>?)

enum class AgentTone { Attention, Working, Calm, Done, Error }

val NO_BEACON = BeaconView(false, "off", emptyList(), emptyList())

fun parseBeacon(body: JsonObject): BeaconView = BeaconView(
    available = (body["available"] as? JsonPrimitive)?.booleanOrNull == true,
    reason = body.text("reason", 40).ifEmpty { null },
    sessions = body.objects("sessions", MAX_SESSIONS).mapNotNull { session ->
        AgentSession(
            id = session.id("id") ?: return@mapNotNull null,
            title = session.text("title", 120),
            project = session.text("project", 120),
            branch = session.text("branch", 120),
            state = session.text("state", 40),
            activity = session.text("activity", 300),
            lastMessage = session.text("lastMessage", MAX_MESSAGE),
            lastEventMs = session.number("lastEventMs"),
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
            plan = request.text("plan", 16_000),
            createdMs = request.number("createdMs"),
        )
    },
)

fun parseResult(body: JsonObject): BeaconResult = BeaconResult(
    request = body.number("request")?.toInt(),
    ok = (body["ok"] as? JsonPrimitive)?.booleanOrNull == true,
    error = body.text("error", 120).ifEmpty { null },
    lastMessage = body["lastMessage"]?.let { clean(it, MAX_MESSAGE) },
    steps = (body["steps"] as? JsonArray)?.takeLast(MAX_STEPS)?.filterIsInstance<JsonObject>()?.map { step ->
        AgentStep(step.text("kind", 20), step.text("label", 300), step.text("status", 20), step.number("durationMs"))
    },
)

fun stateWords(state: String): String = when (state) {
    "needs_permission" -> "Needs permission"
    "needs_answer" -> "Has a question"
    "needs_plan_approval" -> "Plan to approve"
    "needs_mcp_input" -> "Needs input"
    "working" -> "Working"
    "starting" -> "Starting"
    "idle" -> "Idle"
    "done" -> "Done"
    "error" -> "Error"
    "stalled" -> "Stalled"
    "ended" -> "Ended"
    else -> state.replace('_', ' ').replaceFirstChar { it.uppercase() }
}

fun stateTone(state: String): AgentTone = when {
    state.startsWith("needs_") || state == "stalled" -> AgentTone.Attention
    state == "working" || state == "starting" -> AgentTone.Working
    state == "done" -> AgentTone.Done
    state == "error" -> AgentTone.Error
    else -> AgentTone.Calm
}

fun canAcknowledge(state: String) = state == "done" || state == "error" || state == "stalled"

fun ask(request: AgentRequest): String = when (request.kind) {
    "question" -> "Has a question"
    "plan" -> "Plan to approve"
    else -> "Needs permission"
}

fun gist(request: AgentRequest): String = when (request.kind) {
    "question" -> request.questions.firstOrNull()?.question.orEmpty()
    "plan" -> request.plan.lineSequence().firstOrNull { it.isNotBlank() }.orEmpty()
    else -> "${request.tool.ifEmpty { "Tool" }}: ${request.preview.lineSequence().firstOrNull().orEmpty()}"
}.trim().take(GIST)

fun duration(millis: Long): String = when {
    millis < 10_000 -> "%.1fs".format(millis / 1000.0)
    millis < 60_000 -> "${millis / 1000}s"
    millis < 3_600_000 -> "%dm%02ds".format(millis / 60_000, millis / 1000 % 60)
    else -> "%dh%02dm".format(millis / 3_600_000, millis / 60_000 % 60)
}

fun ago(eventMs: Long, nowMs: Long): String {
    val seconds = ((nowMs - eventMs) / 1000).coerceAtLeast(0)
    return when {
        seconds < 60 -> "now"
        seconds < 3_600 -> "${seconds / 60} min"
        seconds < 86_400 -> "${seconds / 3_600} h"
        else -> "${seconds / 86_400} d"
    }
}

fun failure(error: String?): String = when (error) {
    "off" -> "Claude agents are off on your PC."
    "not-installed" -> "Beacon isn't installed on your PC."
    "not-running" -> "Beacon isn't running on your PC."
    "unknown" -> "That request or session is gone."
    "invalid" -> "Your PC couldn't accept that."
    "not-allowed" -> "Beacon didn't allow that."
    "offline" -> "Not connected to your PC."
    "timeout" -> "No answer from your PC."
    null -> "That didn't go through."
    else -> error
}

fun answers(questions: List<AgentQuestion>, picks: Map<Int, Set<String>>): Map<String, String>? =
    questions.withIndex().associate { (index, question) ->
        question.question to question.options.filter { it in picks[index].orEmpty() }.joinToString(", ")
    }.takeIf { chosen -> chosen.values.none { it.isEmpty() } }

private fun JsonObject.text(key: String, max: Int) = this[key]?.let { clean(it, max) }.orEmpty()

private fun JsonObject.number(key: String) = (this[key] as? JsonPrimitive)?.takeIf { !it.isString }?.longOrNull

private fun JsonObject.id(key: String) = (this[key] as? JsonPrimitive)?.takeIf { it.content.length <= 80 }?.toString()

private fun JsonObject.objects(key: String, max: Int) = (this[key] as? JsonArray).orEmpty().take(max).filterIsInstance<JsonObject>()

private fun clean(value: JsonElement, max: Int) = ((value as? JsonPrimitive)?.takeIf { it.isString }?.content ?: "")
    .take(max)
    .filter { it == '\n' || !it.isISOControl() }

const val MAX_PROMPT = 8_000
private const val MAX_SESSIONS = 50
private const val MAX_REQUESTS = 50
private const val MAX_QUESTIONS = 8
private const val MAX_OPTIONS = 12
private const val MAX_MESSAGE = 2_000
private const val MAX_STEPS = 100
private const val GIST = 160
