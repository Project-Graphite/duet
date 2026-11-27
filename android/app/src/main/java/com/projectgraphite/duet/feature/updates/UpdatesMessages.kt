package com.projectgraphite.duet.feature.updates

import kotlinx.serialization.Serializable

@Serializable
data class AppUpdate(val version: String, val size: Long, val sha256: String, val notes: String = "")

@Serializable
data class AppUpdateGet(val version: String)

@Serializable
data class AppUpdateFetch(val version: String, val t: String = "appUpdateFetch")
