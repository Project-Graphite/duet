package com.projectgraphite.duet.feature.beacon

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull

class AgentSession(val id: String, val title: String, val project: String, val state: String, val lastMessage: String)

class AgentQuestion(val question: String, val options: List<String>)

class AgentRequest(val id: String, val sessionId: String?, val kind: String, val tool: String, val preview: String, val questions: List<AgentQuestion>, val plan: String)

class BeaconView(val available: Boolean, val reason: String?, val sessions: List<AgentSession>, val pending: List<AgentRequest>) {
    val offered: Boolean get() = available || (reason != null && reason != "off")
}

val NO_BEACON = BeaconView(false, "off", emptyList(), emptyList())

fun parseBeacon(body: JsonObject): BeaconView = BeaconView(
    available = (body["available"] as? JsonPrimitive)?.booleanOrNull == true,
    reason = body.text("reason", 40).ifEmpty { null },
    sessions = body.objects("sessions", MAX_SESSIONS).mapNotNull { session ->
        AgentSession(
            id = session.id("id") ?: return@mapNotNull null,
            title = session.text("title", 120),
            project = session.text("project", 120),
            state = session.text("state", 40),
            lastMessage = session.text("lastMessage", 2_000),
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
                AgentQuestion(question.text("question", 500), (question["options"] as? JsonArray).orEmpty().take(MAX_OPTIONS).map { clean(it, 200) }.filter { it.isNotEmpty() })
            },
            plan = request.text("plan", 8_000),
        )
    },
)

private fun JsonObject.text(key: String, max: Int) = this[key]?.let { clean(it, max) }.orEmpty()

private fun JsonObject.id(key: String) = (this[key] as? JsonPrimitive)?.takeIf { it.content.length <= 80 }?.toString()

private fun JsonObject.objects(key: String, max: Int) = (this[key] as? JsonArray).orEmpty().take(max).filterIsInstance<JsonObject>()

private fun clean(value: JsonElement, max: Int) = ((value as? JsonPrimitive)?.takeIf { it.isString }?.content ?: "")
    .take(max)
    .filter { it == '\n' || !it.isISOControl() }

private const val MAX_SESSIONS = 50
private const val MAX_REQUESTS = 50
private const val MAX_QUESTIONS = 8
private const val MAX_OPTIONS = 10
