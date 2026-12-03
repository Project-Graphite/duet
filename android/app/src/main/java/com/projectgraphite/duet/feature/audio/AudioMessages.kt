package com.projectgraphite.duet.feature.audio

import kotlinx.serialization.Serializable

@Serializable
data class AudioReady(val codec: String, val sampleRate: Int, val channels: Int, val t: String = "streamReady")

@Serializable
data class AudioRequest(val on: Boolean, val t: String = "audioRequest")

@Serializable
data class AudioState(val state: String, val via: String? = null, val error: String? = null)

internal val AudioState.hasWifiPlayback get() = via == "wifi" || via == AUDIO_OVER_SCRCPY
