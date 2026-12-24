package com.projectgraphite.duet.feature.beacon

import kotlinx.serialization.Serializable

class TalkEntry(val id: Long, val role: String, val text: String, val at: Long?)

class Talk(val entries: List<TalkEntry>, val start: Long, val end: Long, val fresh: Boolean)

val NO_TALK = Talk(emptyList(), 0, 0, true)

enum class Delivery { Waiting, Sending, Sent, Unsure, Failed }

@Serializable
data class Outgoing(val id: Long, val session: String, val text: String, val delivery: Delivery = Delivery.Waiting, val error: String? = null)

sealed interface TalkRow {
    val key: String

    class Time(override val key: String, val at: Long) : TalkRow
    class Said(override val key: String, val mine: Boolean, val text: String) : TalkRow
    class Worked(override val key: String, val steps: List<String>) : TalkRow
    class Leaving(override val key: String, val message: Outgoing) : TalkRow
}

fun Talk?.with(part: Talk): Talk = when {
    this == null || part.fresh -> part
    part.start == end -> Talk(entries + part.entries, start, part.end, false)
    part.end == start -> Talk(part.entries + entries, part.start, end, false)
    else -> this
}

fun undelivered(outgoing: List<Outgoing>, talk: Talk?): List<Outgoing> = outgoing.filterNot { message ->
    (message.delivery == Delivery.Sent || message.delivery == Delivery.Unsure) && talk?.entries.orEmpty().any { it.role == "user" && (it.at ?: 0) > message.id - CLOCK_DRIFT && message.text.trim() in it.text }
}

fun talkRows(talk: Talk?, outgoing: List<Outgoing>): List<TalkRow> = buildList {
    val leaving = undelivered(outgoing, talk).sortedBy { it.id }.toMutableList()
    val steps = mutableListOf<String>()
    var worked = ""
    var last: Long? = null
    var previous = -1L
    var part = 0
    fun finishSteps() {
        if (steps.isNotEmpty()) add(TalkRow.Worked(worked, steps.toList()))
        steps.clear()
    }
    fun leaveBefore(at: Long) {
        while (leaving.firstOrNull()?.let { it.id < at } == true) {
            finishSteps()
            leaving.removeAt(0).let { add(TalkRow.Leaving("out${it.id}", it)) }
        }
    }
    talk?.entries.orEmpty().forEach { entry ->
        part = if (entry.id == previous) part + 1 else 0
        previous = entry.id
        val key = "${entry.id}/$part"
        entry.at?.let { at ->
            leaveBefore(at)
            if (last?.let { at - it < PAUSE } != true) {
                finishSteps()
                add(TalkRow.Time("at$key", at))
            }
            last = at
        }
        if (entry.role == "tool") {
            if (steps.isEmpty()) worked = key
            steps += entry.text
        } else {
            finishSteps()
            add(TalkRow.Said(key, entry.role == "user", entry.text))
        }
    }
    finishSteps()
    leaveBefore(Long.MAX_VALUE)
}

private const val CLOCK_DRIFT = 120_000L
private const val PAUSE = 1_800_000L
