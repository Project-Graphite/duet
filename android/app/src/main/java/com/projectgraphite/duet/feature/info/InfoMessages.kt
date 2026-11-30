package com.projectgraphite.duet.feature.info

import kotlinx.serialization.Serializable

@Serializable
data class PcBattery(val level: Int, val charging: Boolean)

@Serializable
data class PcStatus(
    val locked: Boolean,
    val idleSeconds: Long,
    val cpu: Int,
    val memoryUsed: Long,
    val memoryTotal: Long,
    val diskFree: Long,
    val diskTotal: Long,
    val battery: PcBattery? = null,
    val network: String,
)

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
