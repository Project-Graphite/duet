@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.feature.wirelessdebugging

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.Serializable

@Serializable
data class AdbState(
    val wirelessDebugging: Boolean,
    val canEnable: Boolean,
    val tlsPort: Int?,
    val pairingPort: Int?,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val developerOptions: Boolean = false,
    val t: String = "adb",
)
