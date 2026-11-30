package com.projectgraphite.duet.core.link

import android.content.Context
import androidx.core.content.edit
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.Serializable

@Serializable
internal data class AwayChoice(val on: Boolean = false, val endpoints: List<String> = emptyList(), val pending: Boolean = false) {
    fun dialEndpoints() = if (on) awayEndpoints(endpoints) else emptyList()

    fun received(on: Boolean): Pair<AwayChoice, Boolean> = when {
        pending && on != this.on -> this to true
        else -> copy(on = on, pending = false) to false
    }
}

internal class AwayChoices(context: Context) {
    private val prefs = context.getSharedPreferences("away", Context.MODE_PRIVATE)
    private val _all = MutableStateFlow(prefs.all.mapNotNull { (id, value) -> (value as? String)?.let { id to DuetJson.decodeFromString<AwayChoice>(it) } }.toMap())
    val all: StateFlow<Map<String, AwayChoice>> = _all.asStateFlow()

    fun of(pcId: String) = _all.value[pcId] ?: AwayChoice()

    @Synchronized
    fun receive(pcId: String, on: Boolean): Boolean {
        val (updated, mustSend) = of(pcId).received(on)
        save(pcId, updated)
        return mustSend
    }

    @Synchronized
    fun choose(pcId: String, on: Boolean) = save(pcId, of(pcId).copy(on = on, pending = true))

    @Synchronized
    fun storeEndpoints(pcId: String, endpoints: List<String>) = save(pcId, of(pcId).copy(endpoints = endpoints))

    @Synchronized
    fun remove(pcId: String) {
        prefs.edit { remove(pcId) }
        _all.value = _all.value - pcId
    }

    private fun save(pcId: String, choice: AwayChoice) {
        if (_all.value[pcId] == choice) return
        prefs.edit { putString(pcId, DuetJson.encodeToString(choice)) }
        _all.value = _all.value + (pcId to choice)
    }
}
