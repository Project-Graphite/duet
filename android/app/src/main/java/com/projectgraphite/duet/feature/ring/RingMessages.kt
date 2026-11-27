package com.projectgraphite.duet.feature.ring

import kotlinx.serialization.Serializable

@Serializable
data class RingState(val ringing: Boolean, val t: String = "ringState")

@Serializable
data class PcRingState(val ringing: Boolean)

@Serializable
data class PcCommand(val t: String)
