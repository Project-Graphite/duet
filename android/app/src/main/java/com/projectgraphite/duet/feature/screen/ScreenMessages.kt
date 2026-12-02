@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.protocol.VIDEO_BITRATES
import com.projectgraphite.duet.core.protocol.VIDEO_FPS
import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

@Serializable
data class ScreenStreamRequest(val maxSize: Int, val fps: Int, val bitrate: Int, val control: Boolean = false, val keepAlive: Boolean = false) {
    init {
        if (maxSize !in SCREEN_SIZES || fps !in VIDEO_FPS || bitrate !in VIDEO_BITRATES) throw SerializationException("screen request out of range")
    }
}

@Serializable
data class ScreenReady(val codec: String, val width: Int, val height: Int, val fps: Int, val control: Boolean, val displayRefresh: Int, val t: String = "streamReady")

@Serializable
data class ScreenRequest(val on: Boolean, val t: String = "screenRequest")

@Serializable
data class ScreenState(val state: String, val error: String? = null, val via: String? = null)

@Serializable
data class WirelessDebuggingRequest(val on: Boolean, val id: String? = null)

@Serializable
data class WirelessDebuggingState(
    val on: Boolean,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val port: Int? = null,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val error: String? = null,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val id: String? = null,
    val t: String = "wirelessDebuggingState",
)

@Serializable
data class PointerLine(val action: String, val x: Float, val y: Float) {
    init {
        if (action !in POINTER_ACTIONS || x !in 0f..1f || y !in 0f..1f) throw SerializationException("pointer line out of range")
    }
}

@Serializable
data class ScrollLine(val x: Float, val y: Float, val dx: Float = 0f, val dy: Float = 0f) {
    init {
        if (x !in 0f..1f || y !in 0f..1f || dx !in -MAX_SCROLL..MAX_SCROLL || dy !in -MAX_SCROLL..MAX_SCROLL) throw SerializationException("scroll line out of range")
    }
}

@Serializable
data class KeyLine(val key: String) {
    init {
        if (key.length > MAX_KEY_CHARS) throw SerializationException("key line too long")
    }
}

@Serializable
data class TextLine(val value: String) {
    init {
        if (value.length > MAX_TEXT_CHARS) throw SerializationException("text line too long")
    }
}

val SCREEN_SIZES = 144..8192
const val MAX_SCROLL = 100f
const val MAX_KEY_CHARS = 32
const val MAX_TEXT_CHARS = 1000
private val POINTER_ACTIONS = setOf("down", "move", "up", "cancel")
