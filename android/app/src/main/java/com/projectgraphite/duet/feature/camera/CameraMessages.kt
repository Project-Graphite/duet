package com.projectgraphite.duet.feature.camera

import com.projectgraphite.duet.core.protocol.VIDEO_BITRATES
import com.projectgraphite.duet.core.protocol.VIDEO_FPS
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

@Serializable
enum class Facing {
    @SerialName("back") Back,
    @SerialName("front") Front,
}

@Serializable
data class CameraRequest(val facing: Facing, val width: Int, val height: Int, val fps: Int, val bitrate: Int, val orientation: String = "auto") {
    init {
        if (width !in CAMERA_SIDES || height !in CAMERA_SIDES || fps !in VIDEO_FPS || bitrate !in VIDEO_BITRATES || orientation !in ORIENTATIONS) throw SerializationException("camera request out of range")
    }
}

val CAMERA_SIDES = 16..8192
val ORIENTATIONS = setOf("auto", "landscape", "portrait")

@Serializable
data class OrientationControl(val value: String) {
    init {
        if (value !in ORIENTATIONS) throw SerializationException("unknown orientation")
    }
}

@Serializable
data class CameraReady(
    val codec: String,
    val width: Int,
    val height: Int,
    val fps: Int,
    val facing: Facing,
    val facings: List<Facing>,
    val rates: List<Int>,
    val t: String = "streamReady",
)

@Serializable
data class FacingControl(val value: Facing)
