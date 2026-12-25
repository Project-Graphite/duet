package com.projectgraphite.duet.core

import android.content.Context
import android.content.SharedPreferences
import androidx.core.content.edit
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.Serializable
import java.security.MessageDigest
import java.util.Base64
import java.util.UUID

@Serializable
data class PairedPc(val id: String, val name: String, val tokenHash: String)

class AppPreferences(context: Context) {
    private val prefs = context.getSharedPreferences("duet", Context.MODE_PRIVATE)

    val deviceId: String = prefs.getString("deviceId", null) ?: UUID.randomUUID().toString().also { prefs.edit { putString("deviceId", it) } }

    val stayAvailable = flag("stayAvailable", true)

    val disconnected = flag("disconnected", false)

    val appLock = flag("appLock", false)

    val awayOnMetered = flag("awayOnMetered", true)

    val saveMobileData = flag("saveMobileData", true)

    val appearance = AppearancePreference(prefs)

    var features: FeatureSelection
        get() = prefs.getString("features", null)?.let { DuetJson.decodeFromString<FeatureSelection>(it) } ?: FeatureSelection()
        set(value) = prefs.edit { putString("features", DuetJson.encodeToString(value)) }

    fun flag(key: String, default: Boolean) = BooleanPreference(prefs, key, default)

    fun text(key: String): String? = prefs.getString(key, null)

    fun text(key: String, value: String?) = prefs.edit { putString(key, value) }

    fun takeLegacy(key: String): Boolean? {
        if (!prefs.contains(key)) return null
        return prefs.getBoolean(key, false).also { prefs.edit { remove(key) } }
    }
}

class BooleanPreference(private val prefs: SharedPreferences, private val key: String, default: Boolean) {
    private val _state = MutableStateFlow(prefs.getBoolean(key, default))
    val state: StateFlow<Boolean> = _state.asStateFlow()

    fun set(value: Boolean) {
        prefs.edit { putBoolean(key, value) }
        _state.value = value
    }

    fun commit(value: Boolean) {
        prefs.edit(commit = true) { putBoolean(key, value) }
        _state.value = value
    }
}

enum class Appearance { System, Light, Dark }

class AppearancePreference(private val prefs: SharedPreferences) {
    private val _state = MutableStateFlow(Appearance.entries.firstOrNull { it.name == prefs.getString(KEY, null) } ?: Appearance.System)
    val state: StateFlow<Appearance> = _state.asStateFlow()

    fun set(value: Appearance) {
        prefs.edit { putString(KEY, value.name) }
        _state.value = value
    }

    private companion object {
        const val KEY = "appearance"
    }
}

class TrustStore(context: Context) {
    private val prefs = context.getSharedPreferences("trust", Context.MODE_PRIVATE)

    private val _pcs = MutableStateFlow(load())
    val pcs: StateFlow<List<PairedPc>> = _pcs.asStateFlow()

    private fun load(): List<PairedPc> = prefs.getString("pcs", null)?.let { DuetJson.decodeFromString<List<PairedPc>>(it) } ?: emptyList()

    private fun save(pcs: List<PairedPc>) {
        prefs.edit { putString("pcs", DuetJson.encodeToString(pcs)) }
        _pcs.value = pcs
    }

    fun add(id: String, name: String, token: ByteArray) = save(_pcs.value.filter { it.id != id } + PairedPc(id, name, hash(token)))

    fun rename(id: String, name: String) = save(_pcs.value.map { if (it.id == id) it.copy(name = name) else it })

    fun remove(id: String) = save(_pcs.value.filter { it.id != id })

    fun find(id: String): PairedPc? = _pcs.value.firstOrNull { it.id == id }

    fun verify(id: String, token: String): Boolean {
        val pc = find(id) ?: return false
        val bytes = runCatching { Base64.getDecoder().decode(token) }.getOrNull() ?: return false
        return MessageDigest.isEqual(Base64.getDecoder().decode(pc.tokenHash), Base64.getDecoder().decode(hash(bytes)))
    }

    private fun hash(token: ByteArray): String = Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-256").digest(token))
}
