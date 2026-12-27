package com.projectgraphite.duet.feature.mods

import android.content.Context
import com.projectgraphite.duet.core.AppPreferences
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

internal const val AGENTS = "agents"

@Serializable
internal class OldMessage(val session: String, val text: String, val delivery: Standing = Standing.Waiting, val error: String? = null) {
    fun kept(pcs: List<String>): KeptText {
        val session = DuetJson.parseToJsonElement(session)
        return KeptText(
            pcs.singleOrNull().orEmpty(), AGENTS, buildJsonObject {
                put("act", "say")
                put("session", session)
            },
            text, about = "session/${(session as JsonPrimitive).content.substringAfter(':')}", place = ModPlace(AGENTS, with = buildJsonObject { put("session", session) }),
            standing = if (delivery == Standing.Sending || delivery == Standing.Waiting && pcs.size > 1) Standing.Unsure else delivery, words = error,
        )
    }
}

internal fun carriedNotify(taken: (String) -> Boolean?): Boolean? {
    val offered = taken("beacon.offered")
    val before = listOf(taken("beacon.notify"), taken("beacon.finished"))
    return taken("beacon.tell") ?: before.contains(true).takeIf { it || offered == true }
}

internal fun carryAgents(context: Context, preferences: AppPreferences, pcs: List<String>, outbox: ModOutbox): String? {
    preferences.takeLegacy("popup.$AGENTS")
    val written = context.getSharedPreferences(AGENTS, Context.MODE_PRIVATE).getString("outbox", null)?.let { DuetJson.decodeFromString<List<OldMessage>>(it) }.orEmpty()
    val left = written.filter { it.delivery != Standing.Sent }
    if (left.isNotEmpty() && pcs.isNotEmpty()) outbox.carry(left.map { it.kept(pcs) })
    context.deleteSharedPreferences(AGENTS)
    return carriedNotify(preferences::takeLegacy)?.let {
        preferences.flag(TELL + AGENTS, true).set(it)
        AGENTS
    }
}
