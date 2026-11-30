package com.projectgraphite.duet.feature.pcremote

import kotlinx.serialization.Serializable

@Serializable
data class PcMediaKey(val key: String, val t: String = "pcMediaKey")

@Serializable
data class OpenUrl(val request: Long, val url: String, val t: String = "openUrl")

@Serializable
data class OpenUrlResult(val request: Long, val ok: Boolean, val error: String? = null)

private val LINK = Regex("""https?://[^\s<>"'/?#]+[^\s<>"']*""", RegexOption.IGNORE_CASE)

fun firstLink(text: String?): String? = text?.let(LINK::find)?.value?.trimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}')

fun OpenUrlResult.message(pcName: String): String = when {
    ok -> "Opened on $pcName"
    error == "locked" -> "Your PC is locked."
    error == "busy" -> "Try again in a moment."
    error == "failed" -> "Your PC could not open the link."
    else -> "That link cannot be opened."
}
