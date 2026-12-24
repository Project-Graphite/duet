package com.projectgraphite.duet.feature.beacon

import android.content.Context
import androidx.core.content.edit
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.SerializationException

class AgentOutbox(context: Context) {
    private val stored = context.getSharedPreferences("agents", Context.MODE_PRIVATE)
    private val _messages = MutableStateFlow(load())
    val messages: StateFlow<List<Outgoing>> = _messages.asStateFlow()

    fun waiting() = messages.value.filter { it.delivery == Delivery.Waiting }

    @Synchronized
    fun add(session: String, text: String): Outgoing {
        val message = Outgoing(maxOf(System.currentTimeMillis(), (messages.value.lastOrNull()?.id ?: 0) + 1), session, text)
        save((messages.value + message).takeLast(KEPT))
        return message
    }

    @Synchronized
    fun update(id: Long, change: (Outgoing) -> Outgoing) = save(messages.value.map { if (it.id == id) change(it) else it })

    fun remove(id: Long) = drop(messages.value.filter { it.id == id })

    @Synchronized
    fun drop(delivered: List<Outgoing>) {
        if (delivered.isNotEmpty()) save(messages.value.filter { message -> delivered.none { it.id == message.id } })
    }

    private fun save(messages: List<Outgoing>) {
        _messages.value = messages
        stored.edit { putString(KEY, DuetJson.encodeToString(messages)) }
    }

    private fun load(): List<Outgoing> = try {
        stored.getString(KEY, null)?.let { DuetJson.decodeFromString<List<Outgoing>>(it) }.orEmpty().map { if (it.delivery == Delivery.Sending) it.copy(delivery = Delivery.Unsure) else it }
    } catch (_: SerializationException) {
        emptyList()
    }

    private companion object {
        const val KEY = "outbox"
        const val KEPT = 40
    }
}
