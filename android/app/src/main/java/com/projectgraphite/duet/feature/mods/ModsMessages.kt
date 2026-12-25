package com.projectgraphite.duet.feature.mods

import kotlinx.serialization.Serializable

@Serializable
data class ModsLook(val t: String = "modsLook")

@Serializable
data class ModPress(val request: Int, val key: String, val t: String = "modPress")

@Serializable
data class ModPressed(val request: Int, val ok: Boolean = false, val text: String? = null)

@Serializable
data class ModKey(val id: String, val title: String, val icon: String, val app: String, val tile: Boolean = false, val running: Boolean = false, val on: Boolean = false)

@Serializable
data class ModsState(val keys: List<ModKey> = emptyList()) {
    val tile get() = keys.firstOrNull { it.tile }
}