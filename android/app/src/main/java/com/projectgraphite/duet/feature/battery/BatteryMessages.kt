package com.projectgraphite.duet.feature.battery

import kotlinx.serialization.Serializable

@Serializable
data class Battery(val level: Int, val charging: Boolean, val t: String = "battery")
