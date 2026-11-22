package com.projectgraphite.duet.link

import android.content.Context
import androidx.core.content.edit
import com.projectgraphite.duet.protocol.DuetJson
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

    private val _stayAvailable = MutableStateFlow(prefs.getBoolean("stayAvailable", true))
    val stayAvailable: StateFlow<Boolean> = _stayAvailable.asStateFlow()

    private val _mirrorNotifications = MutableStateFlow(prefs.getBoolean("mirrorNotifications", true))
    val mirrorNotifications: StateFlow<Boolean> = _mirrorNotifications.asStateFlow()

    private val _disconnected = MutableStateFlow(prefs.getBoolean("disconnected", false))
    val disconnected: StateFlow<Boolean> = _disconnected.asStateFlow()

    fun setDisconnected(value: Boolean) {
        prefs.edit { putBoolean("disconnected", value) }
        _disconnected.value = value
    }

    fun setStayAvailable(value: Boolean) {
        prefs.edit { putBoolean("stayAvailable", value) }
        _stayAvailable.value = value
    }

    fun setMirrorNotifications(value: Boolean) {
        prefs.edit { putBoolean("mirrorNotifications", value) }
        _mirrorNotifications.value = value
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
