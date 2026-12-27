package com.projectgraphite.duet.feature.mods

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

internal const val MODS_VERSION = 2

@Serializable
data class ModsLook(val v: Int = MODS_VERSION, val t: String = "modsLook")

@Serializable
data class ShownView(val id: Long, val mod: String, val widget: String?, val with: JsonElement?)

@Serializable
data class ModsShown(val keys: Boolean, val notices: Boolean, val views: List<ShownView>, val t: String = "modsShown")

@Serializable
data class ModAsk(
    val request: Int, val mod: String, val what: String, val with: JsonElement,
    val text: String? = null, val chosen: Map<String, List<String>>? = null, val once: String? = null, val t: String = "modAsk",
)

@Serializable
data class ModPress(val request: Int, val key: String, val t: String = "modPress")

@Serializable
data class ModPressed(val request: Int, val ok: Boolean = false, val text: String? = null)

@Serializable
data class ModKey(val id: String, val title: String, val icon: String? = null, val app: String, val tile: Boolean = false, val running: Boolean = false, val on: Boolean = false)

@Serializable
data class ModFilter(val key: String, val title: String? = null, val all: String? = null, val choices: List<List<String>> = emptyList())

@Serializable
data class ModWidget(val id: String, val name: String, val icon: String? = null, val page: Boolean = false, val filters: List<ModFilter>? = null)

@Serializable
data class LiveMod(val id: String, val name: String, val icon: String? = null, val state: String? = null, val words: String? = null, val widgets: List<ModWidget>? = null) {
    val trouble get() = words?.takeIf { state != "ready" && it.isNotEmpty() }
    val front get() = widgets.orEmpty().let { widgets -> widgets.firstOrNull { it.page } ?: widgets.firstOrNull() }
}

@Serializable
data class ModsState(val keys: List<ModKey> = emptyList(), val mods: List<LiveMod> = emptyList(), val v: Int? = null) {
    val tile get() = keys.firstOrNull { it.tile }
    val speaks get() = v != null && v >= MODS_VERSION

    fun of(id: String) = mods.firstOrNull { it.id == id }
}

class ModNotice(val raw: JsonObject) {
    val mod = raw.text("mod")
    val name = "$mod/${raw.text("id")}"
    val title = raw.text("title")
    val text = raw.text("text")
    val open = raw.any("open")
    val buttons = raw.objects("buttons").map(::ModButton)
    val until = raw.time("until")
    val quiet = raw.flag("quiet")
    val about = raw.text("about").ifEmpty { null }
    val asks = buttons.any { it.press != null && it.write == null }
}

sealed interface ModAnswer {
    class Value(val value: JsonElement?) : ModAnswer

    class Refused(val why: String) : ModAnswer

    data object Lost : ModAnswer

    data object Silent : ModAnswer

    data object Offline : ModAnswer
}

internal fun modAnswer(body: JsonObject): ModAnswer = body.text("error").let { if (it.isEmpty()) ModAnswer.Value(body.any("value")) else ModAnswer.Refused(it) }
