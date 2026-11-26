package com.projectgraphite.duet.feature.ring

import kotlinx.serialization.Serializable

@Serializable
data class RingState(val ringing: Boolean, val t: String = "ringState")
