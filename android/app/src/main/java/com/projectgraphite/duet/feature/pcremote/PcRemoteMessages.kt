package com.projectgraphite.duet.feature.pcremote

import kotlinx.serialization.Serializable
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong

@Serializable
data class PcMediaKey(val key: String, val t: String = "pcMediaKey")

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

fun OpenUrlResult.message(pcName: String): String = when {
    ok -> "Opened on $pcName"
    error == "locked" -> "Your PC is locked."
    error == "busy" -> "Try again in a moment."
    error == "failed" -> "Your PC could not open the link."
    else -> "That link cannot be opened."
}

fun pcUnderstandsRemote(pcApp: String?): Boolean {
    val parts = pcApp?.split('.')?.takeIf { it.size == 3 }?.map { it.toIntOrNull() ?: return true } ?: return true
    return parts.all { it == 0 } || parts[0] > 2 || parts[0] == 2 && parts[1] >= 7
}
