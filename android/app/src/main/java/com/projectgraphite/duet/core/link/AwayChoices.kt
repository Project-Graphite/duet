package com.projectgraphite.duet.core.link

import android.content.Context
import androidx.core.content.edit
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.Serializable

@Serializable
internal data class AwayChoice(val on: Boolean = false, val relayUrl: String = "", val pending: Boolean = false) {
    fun address() = relayAddress(relayUrl, BuildConfig.DEBUG)?.takeIf { on }

    fun received(on: Boolean?, relayUrl: String?): Pair<AwayChoice, Boolean> {
        val updated = copy(relayUrl = relayUrl ?: this.relayUrl)
        return when {
            on == null -> updated to false
            pending && on != this.on -> updated to true
            else -> updated.copy(on = on, pending = false) to false
        }
    }
}

internal class AwayChoices(context: Context) {
    private val prefs = context.getSharedPreferences("away", Context.MODE_PRIVATE)
    private val _all = MutableStateFlow(prefs.all.mapNotNull { (id, value) -> (value as? String)?.let { id to DuetJson.decodeFromString<AwayChoice>(it) } }.toMap())
    val all: StateFlow<Map<String, AwayChoice>> = _all.asStateFlow()

    fun of(pcId: String) = _all.value[pcId] ?: AwayChoice()

    @Synchronized
    fun receive(pcId: String, on: Boolean?, relayUrl: String?): Boolean {
        val (updated, mustSend) = of(pcId).received(on, relayUrl)
        save(pcId, updated)
        return mustSend
    }

    @Synchronized
    fun choose(pcId: String, on: Boolean) = save(pcId, of(pcId).copy(on = on, pending = true))

    @Synchronized
    fun remove(pcId: String) {
        prefs.edit { remove(pcId) }
        _all.value = _all.value - pcId
    }

    private fun save(pcId: String, choice: AwayChoice) {
        prefs.edit { putString(pcId, DuetJson.encodeToString(choice)) }
        _all.value = _all.value + (pcId to choice)
    }
}
