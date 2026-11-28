package com.projectgraphite.duet.feature.grants

import kotlinx.serialization.Serializable

@Serializable
data class Grants(
    val projectMedia: Boolean,
    val overlay: Boolean,
    val secureSettings: Boolean,
    val accessibility: Boolean,
    val legacyWireless: Boolean,
    val installUpdates: Boolean,
    val dndAccess: Boolean,
    val allFiles: Boolean,
    val t: String = "grants",
)

@Serializable
data class AdbPort(val tlsPort: Int?, val t: String = "adb")
