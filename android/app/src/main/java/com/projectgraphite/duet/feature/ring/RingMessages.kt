@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.feature.ring

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.Serializable

@Serializable
data class RingState(val ringing: Boolean, @EncodeDefault(EncodeDefault.Mode.NEVER) val error: String? = null, val t: String = "ringState")

@Serializable
data class PcRingState(val ringing: Boolean)

@Serializable
data class PcCommand(val t: String)
