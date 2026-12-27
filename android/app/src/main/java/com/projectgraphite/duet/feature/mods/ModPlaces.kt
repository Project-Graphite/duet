package com.projectgraphite.duet.feature.mods

import androidx.compose.runtime.Immutable
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

@Immutable
@Serializable
data class ModPlace(val mod: String, val widget: String? = null, val with: JsonElement? = null)

@Serializable
class SavedView(val place: ModPlace, val view: JsonObject)

@Immutable
class PlaceContent private constructor(val view: ModView, private val above: List<ModRow>, private val under: ModRow?, val earlier: JsonElement?) {
    constructor(view: ModView) : this(view, emptyList(), null, view.earlier)

    val rows = above + view.rows

    fun next(view: ModView) = if (under != null && view.rows.any { if (it.id != null) it.id == under.id else it == under }) PlaceContent(view, above, under, earlier) else PlaceContent(view)

    fun preceded(answer: ModView) = PlaceContent(view, answer.rows + above, under ?: view.rows.firstOrNull(), answer.earlier)
}

class ModPlaces {
    private class Showing(var number: Long, var times: Int = 0, var named: Map<String, ModRow> = emptyMap())

    private val showing = LinkedHashMap<ModPlace, Showing>()
    private var numbers = 0L
    private val _shown = MutableStateFlow(emptyList<ShownView>())
    val shown: StateFlow<List<ShownView>> = _shown.asStateFlow()
    private val _contents = MutableStateFlow(emptyMap<ModPlace, PlaceContent>())
    val contents: StateFlow<Map<ModPlace, PlaceContent>> = _contents.asStateFlow()

    @Synchronized
    fun show(place: ModPlace) {
        showing.getOrPut(place) { Showing(++numbers) }.times++
        tell()
    }

    @Synchronized
    fun hide(place: ModPlace) {
        val known = showing.getValue(place)
        if (--known.times == 0) showing.remove(place)
        tell()
    }

    @Synchronized
    fun again(which: (ModPlace) -> Boolean = { true }) {
        showing.filterKeys(which).values.forEach {
            it.number = ++numbers
            it.named = emptyMap()
        }
        tell()
    }

    fun afresh(place: ModPlace) {
        _contents.update { it - place }
        again { it == place }
    }

    private fun tell() {
        _shown.value = showing.map { (place, known) -> ShownView(known.number, place.mod, place.widget, place.with) }
    }

    @Synchronized
    fun receive(id: Long, said: JsonObject): ModPlace? {
        val (place, known) = showing.entries.firstOrNull { it.value.number == id } ?: return null
        val view = modView(said, known.named)
        known.named = view.named()
        _contents.update { contents ->
            val kept = contents - place + (place to (contents[place]?.next(view) ?: PlaceContent(view)))
            kept - kept.keys.filter { it !in showing }.take((kept.size - KEPT).coerceAtLeast(0)).toSet()
        }
        return place
    }

    fun replace(place: ModPlace, view: ModView) = _contents.update { it + (place to PlaceContent(view)) }

    fun precede(place: ModPlace, asked: JsonElement, answer: ModView) = _contents.update { contents ->
        contents[place]?.takeIf { it.earlier == asked }?.let { contents + (place to it.preceded(answer)) } ?: contents
    }

    fun keepOnly(mods: Set<String>) = _contents.update { contents -> contents.filterKeys { it.mod in mods } }

    fun load(saved: List<SavedView>) = _contents.update { contents -> saved.associate { it.place to PlaceContent(modView(it.view)) } + contents }

    fun saved() = contents.value.map { (place, content) -> SavedView(place, content.view.written()) }

    companion object {
        const val KEPT = 40
    }
}
