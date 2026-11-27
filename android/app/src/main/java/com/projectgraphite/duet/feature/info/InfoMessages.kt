package com.projectgraphite.duet.feature.info

import kotlinx.serialization.Serializable

@Serializable
data class PhoneBattery(val level: Int, val charging: Boolean, val temperature: Double, val health: String)

@Serializable
data class Space(val free: Long, val total: Long)

@Serializable
data class PhoneDisplay(val width: Int, val height: Int, val refresh: Int)

@Serializable
data class PhoneNetwork(val type: String, val address: String?, val linkMbps: Int?)

@Serializable
data class PhoneInfo(
    val android: String,
    val securityPatch: String,
    val model: String,
    val battery: PhoneBattery?,
    val storage: Space,
    val memory: Space,
    val display: PhoneDisplay,
    val network: PhoneNetwork,
    val uptimeSeconds: Long,
    val app: String,
    val t: String = "phoneInfo",
)
