package com.projectgraphite.duet.feature.mods

import androidx.compose.runtime.Immutable
import com.projectgraphite.duet.ui.design.pieces
import com.projectgraphite.duet.ui.design.prepare
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.floatOrNull
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.longOrNull

internal fun JsonObject.text(key: String) = (this[key] as? JsonPrimitive)?.contentOrNull.orEmpty()

internal fun JsonObject.flag(key: String) = (this[key] as? JsonPrimitive)?.booleanOrNull == true

internal fun JsonObject.time(key: String) = (this[key] as? JsonPrimitive)?.longOrNull?.takeIf { it > 0 }

internal fun JsonObject.any(key: String): JsonElement? = this[key]?.takeIf { it != JsonNull }

internal fun JsonObject.objects(key: String) = (this[key] as? JsonArray).orEmpty().filterIsInstance<JsonObject>()

private fun JsonObject.share(key: String) = (this[key] as? JsonPrimitive)?.floatOrNull?.coerceIn(0f, 1f)

enum class ModTone { Plain, Good, Accent, Danger, Muted }

enum class WordsLook { Plain, Quiet, Markdown, Code, Diff }

private inline fun <reified T : Enum<T>> JsonObject.oneOf(key: String, otherwise: T) = text(key).let { said -> enumValues<T>().firstOrNull { it.name.equals(said, ignoreCase = true) } } ?: otherwise

@Immutable
class ModButton(raw: JsonObject) {
    val title = raw.text("title")
    val icon = raw.text("icon")
    val press = raw.any("press")
    val open = raw.any("open")
    val strong = raw.flag("strong")
    val danger = raw.flag("danger")
    val hold = raw.flag("hold")
    val confirm = raw.text("confirm").ifEmpty { null }
    val guarded = raw.flag("guarded")
    val write = raw["write"] as? JsonObject
}

@Immutable
sealed class ModRow(val raw: JsonObject) {
    val id = raw.text("id").ifEmpty { null }

    fun fits(filters: Map<String, String>) = (raw["of"] as? JsonObject)?.let { of -> filters.all { (key, value) -> of.text(key) == value } } ?: true

    override fun equals(other: Any?) = this === other || other is ModRow && raw == other.raw

    override fun hashCode() = raw.hashCode()
}

class HeadRow(raw: JsonObject) : ModRow(raw) {
    val head = raw.text("head")
    val note = raw.text("note")
}

class LineRow(raw: JsonObject) : ModRow(raw) {
    val title = raw.text("title")
    val sub = raw.text("sub")
    val note = raw.text("note")
    val value = raw.text("value")
    val icon = raw.text("icon")
    val tone = raw.oneOf("tone", ModTone.Plain)
    val bar = raw.share("bar")
    val mark = raw.share("mark")
    val at = raw.time("at")
    val open = raw.any("open")
    val press = raw.any("press")
    val buttons = raw.objects("buttons").map(::ModButton)
    val unfolds = open != null && raw.any("here").let { it is JsonPrimitive && (it.isString || it.booleanOrNull == true) }
    val replaces = (raw["here"] as? JsonPrimitive)?.takeIf { unfolds && it.isString }?.content
}

class WordsRow(raw: JsonObject) : ModRow(raw) {
    val text = raw.text("text")
    val look = raw.oneOf("as", WordsLook.Plain)
    val mine = raw.text("from") == "person"
    val said = mine || raw.text("from") == "other"
    internal val pieces by lazy { pieces(text) }
}

class NumbersRow(raw: JsonObject) : ModRow(raw) {
    val numbers = raw.objects("numbers").map { it.text("name") to it.text("value") }
}

class ModBar(raw: JsonObject) {
    val name = raw.text("name")
    val value = (raw["value"] as? JsonPrimitive)?.floatOrNull ?: 0f
    val said = raw.text("said")
    val open = raw.any("open")
}

class BarsRow(raw: JsonObject) : ModRow(raw) {
    val bars = raw.objects("bars").map(::ModBar)
}

class WriteRow(raw: JsonObject, write: JsonObject) : ModRow(raw) {
    val hint = write.text("hint")
    val lines = (write["lines"] as? JsonPrimitive)?.intOrNull ?: 1
    val send = write.text("send")
    val press = write.getValue("press")
    val most = (raw["most"] as? JsonPrimitive)?.intOrNull?.takeIf { it > 0 }
    val keep = raw.flag("keep")
    val about = raw.text("about").ifEmpty { null }
}

class ModPick(raw: JsonObject) {
    val id = raw.text("id")
    val title = raw.text("title").ifEmpty { id }
    val sub = raw.text("sub")
}

class ChooseRow(raw: JsonObject, choose: JsonObject) : ModRow(raw) {
    val group = choose.text("id")
    val many = choose.flag("many")
    val own = choose.flag("own")
    val from = choose.objects("from").map(::ModPick)
    val chosen = (raw["chosen"] as? JsonArray).orEmpty().mapNotNull { (it as? JsonPrimitive)?.contentOrNull }
}

internal fun modRow(raw: JsonObject): ModRow? = when {
    "head" in raw -> HeadRow(raw)
    "title" in raw -> LineRow(raw)
    "text" in raw -> WordsRow(raw)
    "numbers" in raw -> NumbersRow(raw)
    "bars" in raw -> BarsRow(raw)
    "write" in raw -> (raw["write"] as? JsonObject)?.takeIf { it.any("press") != null }?.let { WriteRow(raw, it) }
    "choose" in raw -> (raw["choose"] as? JsonObject)?.let { ChooseRow(raw, it) }
    else -> null
}

@Immutable
class ModView(private val raw: JsonObject, val rows: List<ModRow>) {
    val title = raw.text("title")
    val note = raw.text("note")
    val empty = raw.text("empty")
    val problem = raw.text("problem").ifEmpty { null }
    val now = raw.flag("now")
    val about = raw.text("about").ifEmpty { null }
    val earlier = raw.any("earlier")
    val buttons = raw.objects("buttons").map(::ModButton)

    fun named() = rows.filter { it.id != null }.associateBy { it.id!! }

    fun prepare() = rows.asReversed().forEach { if (it is WordsRow && it.look == WordsLook.Markdown) it.pieces.prepare() }

    fun written() = JsonObject(raw + ("rows" to JsonArray(rows.map { it.raw })))
}

fun modView(said: JsonObject, before: Map<String, ModRow> = emptyMap()) = ModView(
    said,
    said.objects("rows").mapNotNull { row ->
        if (row.size == 1 && "same" in row) before[row.text("same")]
        else before[row.text("id")]?.takeIf { it.raw == row } ?: modRow(row)
    },
)
