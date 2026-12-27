package com.projectgraphite.duet.feature.mods

import android.content.Context
import androidx.core.content.edit
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import java.util.UUID

enum class Standing { Waiting, Sending, Sent, Failed, Unsure }

@Serializable
data class KeptText(
    val pc: String, val mod: String, val press: JsonElement, val text: String,
    val chosen: Map<String, List<String>>? = null, val about: String? = null, val place: ModPlace? = null, val notice: String? = null,
    val once: String = UUID.randomUUID().toString(), val standing: Standing = Standing.Waiting, val words: String? = null, val notBefore: Long = 0,
) {
    val returns get() = standing != Standing.Sending && standing != Standing.Sent

    fun isOf(connected: String) = pc == connected || pc.isEmpty()

    fun isDue(connected: String, now: Long) = pc == connected && standing == Standing.Waiting && notBefore <= now

    fun standsIn(shown: ModPlace, view: ModView?) = mod == shown.mod && (place == shown || about != null && about == view?.about)

    fun answered(answer: ModAnswer, now: Long): KeptText {
        val said = (answer as? ModAnswer.Value)?.value as? JsonObject
        val later = said?.text("later").orEmpty()
        return when {
            later.isNotEmpty() -> copy(standing = Standing.Waiting, words = later, notBefore = now + PAUSE_MILLIS)
            said?.flag("unsure") == true -> copy(standing = Standing.Unsure, words = null)
            answer is ModAnswer.Value -> copy(standing = Standing.Sent, words = null)
            answer is ModAnswer.Refused -> copy(standing = Standing.Failed, words = answer.why)
            else -> copy(standing = Standing.Waiting, words = null)
        }
    }
}

class ModOutbox(context: Context) {
    private val stored = context.getSharedPreferences("mods", Context.MODE_PRIVATE)
    private val _texts = MutableStateFlow(
        stored.getString(KEY, null)?.let { DuetJson.decodeFromString<List<KeptText>>(it) }.orEmpty().map { if (it.standing == Standing.Sending) it.copy(standing = Standing.Waiting) else it },
    )
    val texts: StateFlow<List<KeptText>> = _texts.asStateFlow()

    fun waiting(pc: String) = texts.value.filter { it.pc == pc && it.standing == Standing.Waiting }

    @Synchronized
    fun add(text: KeptText) = save((texts.value + text).takeLast(KEPT))

    @Synchronized
    fun carry(older: List<KeptText>) = save((texts.value + older).takeLast(KEPT), true)

    @Synchronized
    fun drop(gone: (KeptText) -> Boolean) {
        if (texts.value.any(gone)) save(texts.value.filterNot(gone))
    }

    @Synchronized
    fun takeOut(once: String, pc: String, now: Long): KeptText? = texts.value.firstOrNull { it.once == once && it.isDue(pc, now) }?.copy(standing = Standing.Sending)?.also { change(once) { _ -> it } }

    @Synchronized
    fun change(once: String, change: (KeptText) -> KeptText) = save(texts.value.map { if (it.once == once) change(it) else it })

    private fun save(texts: List<KeptText>, now: Boolean = false) {
        _texts.value = texts
        stored.edit(now) { putString(KEY, DuetJson.encodeToString(texts)) }
    }

    private companion object {
        const val KEY = "outbox"
        const val KEPT = 40
    }
}

private const val PAUSE_MILLIS = 5_000L
