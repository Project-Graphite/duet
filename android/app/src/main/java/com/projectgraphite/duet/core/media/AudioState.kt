package com.projectgraphite.duet.core.media

import kotlinx.serialization.Serializable

@Serializable
data class AudioState(val state: String, val via: String? = null, val error: String? = null)
