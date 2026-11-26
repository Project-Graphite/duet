package com.projectgraphite.duet.feature.camera

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

@Serializable
enum class Facing {
    @SerialName("back") Back,
    @SerialName("front") Front,
}

@Serializable
data class CameraRequest(val facing: Facing, val width: Int, val height: Int, val fps: Int, val bitrate: Int)

@Serializable
data class CameraReady(
    val codec: String,
    val width: Int,
    val height: Int,
    val fps: Int,
    val facing: Facing,
    val facings: List<Facing>,
    val t: String = "streamReady",
)

@Serializable
data class BitrateControl(val value: Int)

@Serializable
data class FacingControl(val value: Facing)
