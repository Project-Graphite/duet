package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.core.protocol.VIDEO_BITRATES
import com.projectgraphite.duet.core.protocol.VIDEO_FPS
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

@Serializable
internal data class PcMonitor(val id: String, val name: String, val width: Int, val height: Int, val primary: Boolean)

@Serializable
internal data class PcScreenState(
    val enabled: Boolean,
    val state: String,
    val monitors: List<PcMonitor> = emptyList(),
    val request: Long? = null,
    val error: String? = null,
)

@Serializable
internal data class PcScreenStart(
    val request: Long,
    val monitor: String,
    val maxSize: Int,
    val maxFps: Int,
    val on: Boolean = true,
    val t: String = "pcScreenRequest",
)

@Serializable
internal data class PcScreenStop(val request: Long, val on: Boolean = false, val t: String = "pcScreenRequest")

@Serializable
internal data class PcScreenOpen(
    val request: Long,
    val monitor: String,
    val codec: String,
    val width: Int,
    val height: Int,
    val fps: Int,
    val bitrate: Int,
) {
    init {
        if (codec != "h264" || width !in 2..8192 || height !in 2..8192 || fps !in VIDEO_FPS || bitrate !in VIDEO_BITRATES) {
            throw SerializationException("pcScreen format out of range")
        }
    }
}

@Serializable
internal data class PcScreenReady(val t: String = "streamReady")

@Serializable
internal data class PcScreenKeyframe(val t: String = "keyframe")

@Serializable
internal data class PcPointer(val action: String, val button: String, val x: Float, val y: Float, val t: String = "pointer")

@Serializable
internal data class PcScroll(val x: Float, val y: Float, val dx: Int, val dy: Int, val t: String = "scroll")

@Serializable
internal data class PcKey(val key: String, val modifiers: List<String>, val t: String = "key")

@Serializable
internal data class PcText(val value: String, val t: String = "text")

const val PC_SCREEN_AWAY_NOTE = "Away: lower quality, may use mobile data."

internal fun pcScreenReason(reason: String) = when (reason) {
    "disabled" -> "Allow PC screen on your PC."
    "needs-stream-route" -> "PC screen needs a connection that supports streaming."
    "no-session" -> "Your phone is not connected to this PC."
    "declined" -> "PC screen was declined."
    "timeout" -> "PC screen timed out."
    "locked" -> "Your PC is locked."
    "secure-desktop" -> "Your PC opened a secure screen."
    "monitor-lost" -> "The PC display is no longer available."
    "connection-lost" -> "Connection to PC screen lost."
    "stopped-on-pc" -> "PC screen stopped on your PC."
    else -> "PC screen is unavailable."
}
