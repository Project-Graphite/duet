package com.projectgraphite.duet.feature.media

import kotlinx.serialization.Serializable

@Serializable
data class NowPlaying(
    val app: String,
    val title: String,
    val artist: String,
    val album: String,
    val durationMs: Long,
    val positionMs: Long,
    val playing: Boolean,
    val art: String? = null,
    val t: String = "nowPlaying",
)

@Serializable
data class NothingPlaying(val t: String = "nowPlaying")

@Serializable
data class MediaControl(val action: String, val positionMs: Long? = null)