package com.projectgraphite.duet.feature.mods

import androidx.compose.runtime.Immutable
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

@Immutable
internal class Laid(val key: String, val row: ModRow, val place: ModPlace, val nested: Boolean) {
    val unfolds get() = (row as? LineRow)?.takeIf { it.unfolds }?.let { ModPlace(place.mod, with = it.open) }
}

@Immutable
internal sealed class ModBlock(val key: String) {
    class One(val laid: Laid) : ModBlock(laid.key)

    class Line(val laid: Laid, val first: Boolean, val last: Boolean) : ModBlock(laid.key)

    class Ask(val head: Laid, val body: List<Laid>, val foot: Laid) : ModBlock(head.key)
}

internal fun quiet(text: String) = WordsRow(JsonObject(mapOf("text" to JsonPrimitive(text), "as" to JsonPrimitive("quiet"))))

private fun ModView.inside() = problem?.let { listOf(quiet(it)) } ?: rows.ifEmpty { listOf(quiet(empty)) }

private fun unfolding(place: ModPlace, rows: List<ModRow>, unfolded: Set<ModPlace>, contents: Map<ModPlace, PlaceContent>, before: String): List<Laid> {
    val open = rows.filterIsInstance<LineRow>().filter { it.unfolds }.mapNotNull { line ->
        val opened = ModPlace(place.mod, with = line.open)
        contents[opened]?.takeIf { opened in unfolded }?.let { line to unfolding(opened, if (it.view.problem == null) it.rows.ifEmpty { it.view.inside() } else it.view.inside(), unfolded - opened, contents, "$before${line.id}/").map { laid -> Laid(laid.key, laid.row, laid.place, true) } }
    }
    val instead = open.filter { (line) -> line.replaces != null && rows.any { it.id == line.replaces } }
    return rows.flatMap { row ->
        instead.firstOrNull { (line) -> line.replaces == row.id }?.second
            ?: (listOf(Laid(before + (row.id ?: row.raw.hashCode()), row, place, false)) + (open - instead.toSet()).firstOrNull { (line) -> line === row }?.second.orEmpty())
    }
}

internal fun laid(place: ModPlace, rows: List<ModRow>, unfolded: Set<ModPlace> = emptySet(), contents: Map<ModPlace, PlaceContent> = emptyMap()): List<Laid> {
    val used = HashSet<String>()
    return unfolding(place, rows, unfolded, contents, "").map { laid ->
        var key = laid.key
        while (!used.add(key)) key += "~"
        if (key == laid.key) laid else Laid(key, laid.row, laid.place, laid.nested)
    }
}

internal fun fitting(rows: List<ModRow>, filters: Map<String, String>) = if (filters.isEmpty()) rows else rows.filter { it.fits(filters) }.let { left ->
    left.filterIndexed { index, row -> row !is HeadRow || left.getOrNull(index + 1).let { it != null && it !is HeadRow } }
}

private fun askEnd(laid: List<Laid>, at: Int): Int? {
    val head = laid[at].row as? LineRow ?: return null
    if (head.tone != ModTone.Accent || head.unfolds || head.buttons.isNotEmpty()) return null
    val body = HashSet<String?>()
    var end = at + 1
    while (end < laid.size) {
        val row = laid[end].row
        val belongs = laid[end].nested || when (row) {
            is WordsRow -> !row.said
            is LineRow -> row.unfolds && (row.replaces in body || laid[end - 1].nested)
            is HeadRow -> false
            else -> true
        }
        if (!belongs) break
        body += row.id
        end++
    }
    val foot = laid.getOrNull(end)?.row as? LineRow
    return end.takeIf { it > at + 1 && foot != null && foot.buttons.isNotEmpty() && foot.open == null }
}

internal fun blocks(laid: List<Laid>): List<ModBlock> = buildList {
    var at = 0
    var first = true
    while (at < laid.size) {
        val end = askEnd(laid, at)
        if (end != null) {
            add(ModBlock.Ask(laid[at], laid.subList(at + 1, end), laid[end]))
            at = end + 1
            first = true
            continue
        }
        val here = laid[at++]
        if (here.row is LineRow) {
            val more = at < laid.size && laid[at].row is LineRow && askEnd(laid, at) == null
            add(ModBlock.Line(here, first, !more))
            first = !more
        } else {
            add(ModBlock.One(here))
            first = true
        }
    }
}

internal class Written(val write: Laid, val notes: List<String>)

internal fun written(laid: List<Laid>): Written? {
    val at = laid.indexOfLast { it.row is WriteRow }
    if (at < 0 || laid[at].nested) return null
    val notes = laid.drop(at + 1).map { it.row }.map { row -> (row as? WordsRow)?.takeIf { it.look == WordsLook.Quiet && !it.said }?.text ?: return null }
    return Written(laid[at], notes)
}

internal fun under(above: ModRow?, row: ModRow) = above?.id != null && row.id?.startsWith("${above.id}/") == true
