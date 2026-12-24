package com.projectgraphite.duet.feature.pcremote

import com.projectgraphite.duet.core.pcAppAtLeast
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.R
import kotlinx.serialization.Serializable
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong

@Serializable
data class PcMediaKey(val key: String, val t: String = "pcMediaKey")

@Serializable
data class PcPlaying(val title: String? = null, val artist: String? = null, val playing: Boolean = false, val art: String? = null)

@Serializable
data class OpenUrl(val request: Long, val url: String, val t: String = "openUrl")

@Serializable
data class OpenUrlResult(val request: Long, val ok: Boolean, val error: String? = null)

private val LINK = Regex("""https?://[^\s<>"/?#]+[^\s<>"]*""", RegexOption.IGNORE_CASE)

private val CLOSERS = mapOf(')' to '(', ']' to '[', '}' to '{')

fun firstLink(text: String?): String? {
    val source = text ?: return null
    LINK.matchEntire(source.trim())?.let { return it.value }
    var link = LINK.find(source)?.value ?: return null
    while (true) {
        val last = link.last()
        val opener = CLOSERS[last]
        link = when {
            last in ".,;:!?" || (opener != null && link.count { it == last } > link.count { it == opener }) -> link.dropLast(1)
            else -> return link
        }
    }
}

class PendingLinks {
    private val pending = ConcurrentHashMap.newKeySet<Long>()
    private val requests = AtomicLong()

    fun begin(): Long = requests.incrementAndGet().also(pending::add)

    fun finish(request: Long): Boolean = pending.remove(request)

    fun clear(): Boolean = pending.isNotEmpty().also { pending.clear() }
}

fun OpenUrlResult.message(pcName: String): UiText = when {
    ok -> UiText(R.string.pcremote_opened_on, listOf(pcName))
    error == "locked" -> UiText(R.string.pcremote_locked)
    error == "busy" -> UiText(R.string.pcremote_busy)
    error == "failed" -> UiText(R.string.pcremote_failed)
    else -> UiText(R.string.pcremote_invalid)
}

fun pcUnderstandsRemote(pcApp: String?) = pcAppAtLeast(pcApp, 2, 7)
