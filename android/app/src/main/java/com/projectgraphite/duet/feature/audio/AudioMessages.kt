package com.projectgraphite.duet.feature.audio

import com.projectgraphite.duet.core.media.AudioState
import kotlinx.serialization.Serializable

@Serializable
data class AudioReady(val codec: String, val sampleRate: Int, val channels: Int, val t: String = "streamReady")

@Serializable
data class AudioRequest(val on: Boolean, val t: String = "audioRequest")

internal val AudioState.hasWifiPlayback get() = via == "wifi" || via == AUDIO_OVER_SCRCPY
