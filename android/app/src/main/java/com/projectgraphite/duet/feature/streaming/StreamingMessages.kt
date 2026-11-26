package com.projectgraphite.duet.feature.streaming

import kotlinx.serialization.Serializable

@Serializable
data class StreamRequest(val mode: String, val t: String = "streamRequest")

@Serializable
data class StreamState(val mode: String, val error: String? = null, val via: String? = null)
