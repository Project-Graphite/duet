package com.projectgraphite.duet.feature.updates

import java.io.IOException
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.R
import java.io.InputStream
import java.io.OutputStream
import java.security.MessageDigest

class UpdateOffer(val version: String, val size: Long, val sha256: String, val notes: String)

enum class UpdatePhase { Offered, Downloading, Ready, Installing, Updated, Failed }

data class UpdateState(
    val version: String,
    val notes: String,
    val phase: UpdatePhase,
    val percent: Int = 0,
    val received: Long = 0,
    val size: Long = 0,
    val reason: String? = null,
    val allowed: Boolean = true,
    val confirm: Boolean = false,
)

fun headline(state: UpdateState): UiText = when (state.phase) {
    UpdatePhase.Offered -> UiText(R.string.updates_update_to, listOf(state.version))
    UpdatePhase.Downloading -> UiText(R.string.updates_downloading, listOf(state.percent))
    UpdatePhase.Ready -> UiText(R.string.updates_ready)
    UpdatePhase.Installing -> UiText(R.string.updates_installing)
    UpdatePhase.Updated -> UiText(R.string.updates_updated)
    UpdatePhase.Failed -> UiText(R.string.updates_failed)
}

fun sizeLine(received: Long, size: Long): UiText = UiText(R.string.updates_size_line, listOf(received / MEBIBYTE, size / MEBIBYTE))
fun version(text: String): List<Int>? =
    text.split('.').takeIf { parts -> parts.size == 3 && parts.all { it.length in 1..6 && it.all(Char::isDigit) } }?.map(String::toInt)

fun newer(offered: String, running: String): Boolean {
    val next = version(offered) ?: return false
    val current = version(running)?.takeIf { parts -> parts.any { it > 0 } } ?: return false
    return next.zip(current).firstOrNull { (a, b) -> a != b }?.let { (a, b) -> a > b } ?: false
}

fun offer(update: AppUpdate, running: String): UpdateOffer? {
    if (!newer(update.version, running) || update.size !in 1..MAX_APK_BYTES || !SHA256.matches(update.sha256)) return null
    return UpdateOffer(update.version, update.size, update.sha256.lowercase(), update.notes.take(MAX_NOTES).filter { it == '\n' || !it.isISOControl() }.trim())
}

fun copyChecked(input: InputStream, output: OutputStream, size: Long, sha256: String, progress: (Long) -> Unit): Boolean {
    val digest = MessageDigest.getInstance("SHA-256")
    val buffer = ByteArray(64 * 1024)
    var received = 0L
    while (received < size) {
        val read = input.read(buffer, 0, minOf(buffer.size.toLong(), size - received).toInt())
        if (read == -1) throw IOException("Connection closed after $received of $size bytes")
        digest.update(buffer, 0, read)
        output.write(buffer, 0, read)
        received += read
        progress(received)
    }
    return digest.digest().joinToString("") { "%02x".format(it) } == sha256.lowercase()
}

private val SHA256 = Regex("[0-9a-fA-F]{64}")
private const val MAX_APK_BYTES = 256L * 1024 * 1024
private const val MAX_NOTES = 8_192
private const val MEBIBYTE = 1024.0 * 1024.0
