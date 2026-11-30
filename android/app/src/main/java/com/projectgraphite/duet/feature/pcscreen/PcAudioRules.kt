package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.core.RouteKind

internal const val AWAY_MAX_AUDIO_BITRATE = 128_000

internal fun canStartPcAudio(
    sameSession: Boolean,
    showing: Boolean,
    enabled: Boolean,
    soundWanted: Boolean,
    phoneAudioBlocked: Boolean,
    hasAudio: Boolean,
): Boolean = sameSession && showing && enabled && soundWanted && !phoneAudioBlocked && !hasAudio

internal fun pcSoundSwitchOn(
    soundWanted: Boolean,
    phoneAudioBlocked: Boolean,
    audioActive: Boolean,
    showing: Boolean,
): Boolean = soundWanted && !phoneAudioBlocked && (audioActive || !showing)

internal fun pcAudioPipeWanted(
    sameSession: Boolean,
    viewingLive: Boolean,
    audioPending: Boolean,
    phoneAudioBlocked: Boolean,
): Boolean = sameSession && viewingLive && audioPending && !phoneAudioBlocked

internal fun pcAudioStreamRefusal(
    route: RouteKind,
    codec: String,
    bitrate: Int?,
    sameSession: Boolean,
    viewingLive: Boolean,
    audioMatches: Boolean,
    phoneAudioBlocked: Boolean,
): String? = when {
    route == RouteKind.Away && (codec != "aac" || (bitrate != null && bitrate > AWAY_MAX_AUDIO_BITRATE)) -> "unavailable"
    phoneAudioBlocked -> "busy"
    !sameSession || !viewingLive || !audioMatches -> "unavailable"
    else -> null
}

internal fun pcAudioStateStopReason(wire: PcAudioState, activeRequest: Long?, stoppedLocally: Long): String? {
    if (wire.state !in setOf("idle", "connecting", "on")) return null
    if (activeRequest == null) return null
    if (!wire.enabled) return "disabled"
    if (wire.request == activeRequest && wire.request != stoppedLocally && (wire.error != null || wire.state == "idle")) {
        return wire.error ?: "stopped-on-pc"
    }
    return null
}
