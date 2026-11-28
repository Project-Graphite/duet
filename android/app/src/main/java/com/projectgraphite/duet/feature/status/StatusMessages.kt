package com.projectgraphite.duet.feature.status

import kotlinx.serialization.Serializable

@Serializable
data class PhoneStatus(
    val battery: Int,
    val charging: Boolean,
    val wifi: Int,
    val signal: Int,
    val network: String,
    val bluetooth: Boolean,
    val t: String = "phoneStatus",
)
