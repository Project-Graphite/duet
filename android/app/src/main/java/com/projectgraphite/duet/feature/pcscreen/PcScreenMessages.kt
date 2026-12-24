package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.pcAppAtLeast
import com.projectgraphite.duet.core.protocol.VIDEO_BITRATES
import com.projectgraphite.duet.core.protocol.VIDEO_FPS
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

@Serializable
internal data class PcMonitor(val id: String, val name: String, val width: Int, val height: Int, val primary: Boolean, val x: Int = 0, val y: Int = 0)

@Serializable
internal data class PcScreenState(
    val enabled: Boolean,
    val state: String,
    val monitors: List<PcMonitor> = emptyList(),
    val request: Long? = null,
    val error: String? = null,
    val elevated: Boolean = false,
    val multi: Boolean = false,
    val pictures: Boolean = false,
)

@Serializable
internal data class PcScreenLook(val t: String = "pcScreenLook")

@Serializable
internal data class PcScreenPicture(val monitor: String, val data: String)

@Serializable
internal data class PcScreenStart(
    val request: Long,
    val monitor: String,
    val maxSize: Int,
    val maxFps: Int,
    val monitors: List<String> = listOf(monitor),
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
    val monitors: List<String> = emptyList(),
) {
    val shown get() = monitors.ifEmpty { listOf(monitor) }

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
internal data class PcSas(val t: String = "sas")

@Serializable
internal data class PcCursorMode(val local: Boolean, val t: String = "cursor")

@Serializable
internal data class PcPointer(val action: String, val button: String, val x: Float, val y: Float, val t: String = "pointer")

@Serializable
internal data class PcScroll(val x: Float, val y: Float, val dx: Float, val dy: Float, val t: String = "scroll")

@Serializable
internal data class PcKey(val key: String, val modifiers: List<String>, val t: String = "key")

@Serializable
internal data class PcText(val value: String, val t: String = "text")

internal class PcCursorShape(val width: Int, val height: Int, val hotX: Int, val hotY: Int, val argb: IntArray) {
    companion object {
        fun parse(bytes: ByteArray): PcCursorShape? {
            if (bytes.size < 8) return null
            val buffer = java.nio.ByteBuffer.wrap(bytes)
            val width = buffer.short.toInt() and 0xffff
            val height = buffer.short.toInt() and 0xffff
            val hotX = buffer.short.toInt() and 0xffff
            val hotY = buffer.short.toInt() and 0xffff
            if (width !in 1..128 || height !in 1..128 || hotX >= width || hotY >= height ||
                buffer.remaining() != width * height * 4) return null
            return PcCursorShape(width, height, hotX, hotY, IntArray(width * height) {
                val b = buffer.get().toInt() and 0xff
                val g = buffer.get().toInt() and 0xff
                val r = buffer.get().toInt() and 0xff
                val a = buffer.get().toInt() and 0xff
                (a shl 24) or (r shl 16) or (g shl 8) or b
            })
        }
    }
}

internal fun pcTooOldForScreen(pcApp: String?) = !pcAppAtLeast(pcApp, 2, 5)

internal fun pcScreenReason(reason: String) = UiText(
    when (reason) {
        "too-old" -> R.string.pcscreen_reason_too_old
        "disabled" -> R.string.pcscreen_reason_disabled
        "needs-stream-route" -> R.string.pcscreen_reason_needs_stream_route
        "no-session" -> R.string.pcscreen_reason_no_session
        "declined" -> R.string.pcscreen_reason_declined
        "timeout" -> R.string.pcscreen_reason_timeout
        "locked" -> R.string.pcscreen_reason_locked
        "secure-desktop" -> R.string.pcscreen_reason_secure_desktop
        "monitor-lost" -> R.string.pcscreen_reason_monitor_lost
        "connection-lost" -> R.string.pcscreen_reason_connection_lost
        "stopped-on-pc" -> R.string.pcscreen_reason_stopped_on_pc
        else -> R.string.pcscreen_reason_unavailable
    },
)

internal val AUDIO_BITRATES = 32_000..320_000

@Serializable
internal data class PcAudioState(
    val state: String,
    val enabled: Boolean = true,
    val request: Long? = null,
    val error: String? = null,
)

@Serializable
internal data class PcAudioRequest(
    val request: Long,
    val on: Boolean,
    val t: String = "pcAudioRequest",
)

@Serializable
internal data class PcAudioOpen(
    val request: Long,
    val codec: String,
    val sampleRate: Int,
    val channels: Int,
    val bitrate: Int? = null,
) {
    init {
        val valid = when (codec) {
            "pcm" -> sampleRate == 48_000 && channels == 2 && bitrate == null
            "aac" -> sampleRate == 48_000 && channels == 2 && (bitrate == null || bitrate in AUDIO_BITRATES)
            else -> false
        }
        if (!valid) throw SerializationException("pcAudio format out of range")
    }
}

internal val PC_AUDIO_NOISY_NOTE = UiText(R.string.pcscreen_audio_noisy)

internal val PC_AUDIO_ECHO_NOTE = UiText(R.string.pcscreen_audio_echo)

internal fun pcAudioReason(reason: String) = when (reason) {
    "busy" -> PC_AUDIO_ECHO_NOTE
    else -> UiText(
        when (reason) {
            "disabled" -> R.string.pcscreen_reason_disabled
            "needs-stream-route" -> R.string.pcscreen_audio_needs_stream_route
            "no-session" -> R.string.pcscreen_reason_no_session
            "timeout" -> R.string.pcscreen_audio_timeout
            "capture-lost" -> R.string.pcscreen_audio_capture_lost
            "connection-lost" -> R.string.pcscreen_audio_connection_lost
            "stopped-on-pc" -> R.string.pcscreen_audio_stopped_on_pc
            else -> R.string.pcscreen_audio_unavailable
        },
    )
}
