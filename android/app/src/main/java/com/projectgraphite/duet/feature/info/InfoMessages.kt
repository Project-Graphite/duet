@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.feature.info

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.SerializationException
import kotlinx.serialization.Serializable

@Serializable
data class PcBattery(val level: Int, val charging: Boolean) {
    init {
        if (level !in 0..100) throw SerializationException("battery level out of range")
    }
}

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
) {
    init {
        if (idleSeconds !in 0..MAX_IDLE_SECONDS || cpu !in 0..100 || memoryUsed !in 0..memoryTotal || diskFree !in 0..diskTotal) throw SerializationException("status out of range")
    }
}

private const val MAX_IDLE_SECONDS = 315_360_000L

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
    @EncodeDefault(EncodeDefault.Mode.NEVER) val wallpaper: List<String>? = null,
    val t: String = "phoneInfo",
)
