package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.relay.RelayPeer
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import java.net.InetAddress
import java.net.URI
import java.net.URISyntaxException
import java.nio.ByteBuffer
import java.util.Base64
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

internal val AWAY_PIPE_ID = Regex("[0-9a-fA-F]{64}")
internal const val AWAY_MAX_VIDEO_SIDE = 1280
internal const val AWAY_MAX_VIDEO_FPS = 30
internal const val AWAY_MAX_VIDEO_BITRATE = 3_000_000
internal const val AWAY_MAX_ENDPOINTS = 8
internal const val AWAY_MAX_PIPES = 8
internal const val AWAY_MAX_PIPE_DIALS_PER_MINUTE = 120

internal data class AwayEndpoint(val host: String, val port: Int)

@Serializable
internal data class AwayEndpoints(val endpoints: List<String>, val relay: RelayPeer? = null)

@Serializable
internal data class AwayPipe(val id: String, @SerialName("for") val type: String)

@Serializable
internal data class AwayPipeRefused(val id: String, val reason: String, val t: String = "awayPipeRefused")

internal fun awayEndpoints(values: List<String>): List<AwayEndpoint> = values.asSequence().mapNotNull { value ->
    val address = value.trim()
    if (address.length > 255) return@mapNotNull null
    val authority = if (!address.startsWith("[") && address.count { it == ':' } > 1) "[$address]" else address
    val uri = try {
        URI("tcp://$authority")
    } catch (malformed: URISyntaxException) {
        return@mapNotNull null
    }
    val host = uri.host?.removeSurrounding("[", "]") ?: return@mapNotNull null
    if (uri.rawAuthority != authority || uri.userInfo != null || authority.endsWith(':')) return@mapNotNull null
    AwayEndpoint(host, (if (uri.port == -1) 47824 else uri.port).takeIf { it in 1..65535 } ?: return@mapNotNull null)
}.take(AWAY_MAX_ENDPOINTS).toList()

internal fun InetAddress.awayDialable() = !(isLoopbackAddress || isLinkLocalAddress || isAnyLocalAddress || isMulticastAddress)

internal fun awayPreface(tokenHash: String, pipeId: String?, controlId: ByteArray, time: Long, nonce: ByteArray): ByteArray {
    require(nonce.size == 16 && controlId.size == 32 && (pipeId == null || AWAY_PIPE_ID.matches(pipeId)))
    val mac = Mac.getInstance("HmacSHA256").apply {
        init(SecretKeySpec(Base64.getDecoder().decode(tokenHash), "HmacSHA256"))
    }
    val id = if (pipeId == null) controlId
    else ByteArray(32) { pipeId.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
    val packet = ByteBuffer.allocate(93)
        .put("DUA1".toByteArray(Charsets.US_ASCII))
        .put(if (pipeId == null) 0.toByte() else 1.toByte())
        .putLong(time)
        .put(nonce)
        .put(id)
    mac.update(packet.array(), 0, packet.position())
    return packet.put(mac.doFinal()).array()
}
