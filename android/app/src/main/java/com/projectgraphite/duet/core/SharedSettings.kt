package com.projectgraphite.duet.core

import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.update
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.intOrNull

enum class Owner { Phone, Pc }

class Choice(val value: JsonPrimitive, val label: String)

class Replaced(val id: String, val convert: (JsonPrimitive) -> JsonPrimitive?)

class SharedSetting(val id: String, val label: String, val owner: Owner, val default: JsonPrimitive, val choices: List<Choice> = emptyList(), val replaces: Replaced? = null, val phoneOnly: Boolean = false, val range: IntRange? = null) {
    fun accepts(value: JsonElement): Boolean =
        value is JsonPrimitive && when {
            choices.isNotEmpty() -> choices.any { it.value == value }
            range != null -> !value.isString && value.intOrNull?.let { it in range } == true
            default.isString -> value.isString
            else -> !value.isString && value.booleanOrNull != null
        }
}

fun SharedSetting.replacing(old: String, convert: (JsonPrimitive) -> JsonPrimitive?) = SharedSetting(id, label, owner, default, choices, Replaced(old, convert), phoneOnly, range)

fun toggle(id: String, label: String, owner: Owner, default: Boolean, phoneOnly: Boolean = false) = SharedSetting(id, label, owner, JsonPrimitive(default), phoneOnly = phoneOnly)

fun pick(id: String, label: String, default: Choice, vararg choices: Choice, owner: Owner = Owner.Pc) = SharedSetting(id, label, owner, default.value, choices.toList())

fun choice(value: String, label: String) = Choice(JsonPrimitive(value), label)

fun choice(value: Int, label: String) = Choice(JsonPrimitive(value), label)

@Serializable
data class SettingsMessage(val values: Map<String, JsonElement>, val t: String = "settings")

@Serializable
data class SetSetting(val id: String, val value: JsonElement, val t: String = "setSetting")

class SharedSettings(private val read: (id: String) -> String?, private val write: (id: String, value: String) -> Unit, private val send: (String) -> Boolean) {
    @Volatile private var byId = emptyMap<String, SharedSetting>()
    private val _values = MutableStateFlow(emptyMap<String, JsonPrimitive>())
    val values: StateFlow<Map<String, JsonPrimitive>> = _values.asStateFlow()
    private val _advertised = MutableStateFlow(emptySet<String>())
    val advertised: StateFlow<Set<String>> = _advertised.asStateFlow()

    fun newSession() {
        _advertised.value = emptySet()
    }

    @Synchronized
    fun declare(settings: List<SharedSetting>) {
        check(settings.none { it.id in byId }) { "Two owners declare the same setting" }
        byId = byId + settings.associateBy { it.id }
        _values.update { values -> values + settings.associate { it.id to stored(it) } }
    }

    fun declared(id: String): SharedSetting? = byId[id]

    fun value(id: String): JsonPrimitive = _values.value.getValue(id)

    fun on(id: String): Flow<Boolean> = values.map { it.getValue(id).booleanOrNull == true }.distinctUntilChanged()

    fun isOn(id: String) = value(id).booleanOrNull == true

    fun change(id: String, value: JsonPrimitive): Boolean {
        val setting = byId[id]?.takeIf { it.accepts(value) } ?: return false
        if (setting.owner == Owner.Pc) return send(DuetJson.encodeToString(SetSetting(id, value)))
        apply(setting, value)
        announce()
        return true
    }

    fun receive(type: String, body: JsonObject) {
        when (type) {
            "settings" -> {
                val received = body["values"] as? JsonObject ?: return
                val accepted = received.mapNotNull { (id, value) ->
                    byId[id]?.takeIf { it.owner == Owner.Pc && it.accepts(value) }?.let { id to value as JsonPrimitive }
                }.toMap()
                accepted.forEach { (id, value) -> write(id, value.toString()) }
                _advertised.update { it + received.keys }
                _values.update { it + accepted }
            }
            "setSetting" -> {
                val setting = byId[(body["id"] as? JsonPrimitive)?.content]?.takeIf { it.owner == Owner.Phone && !it.phoneOnly } ?: return
                val value = body["value"]?.takeIf(setting::accepts) as? JsonPrimitive ?: return
                apply(setting, value)
                announce()
            }
        }
    }

    fun announce() {
        send(DuetJson.encodeToString(SettingsMessage(byId.values.filter { it.owner == Owner.Phone }.associate { it.id to value(it.id) })))
    }

    private fun apply(setting: SharedSetting, value: JsonPrimitive) {
        write(setting.id, value.toString())
        _values.update { it + (setting.id to value) }
    }

    private fun stored(setting: SharedSetting): JsonPrimitive =
        (storedPrimitive(setting.id) ?: setting.replaces?.let { old -> storedPrimitive(old.id)?.let(old.convert) })?.takeIf(setting::accepts) ?: setting.default

    private fun storedPrimitive(id: String) = read(id)?.let { DuetJson.parseToJsonElement(it) as? JsonPrimitive }
}
