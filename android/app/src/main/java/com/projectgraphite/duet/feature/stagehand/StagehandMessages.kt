package com.projectgraphite.duet.feature.stagehand

import com.projectgraphite.duet.core.pcAppAtLeast
import kotlinx.serialization.Serializable

@Serializable
data class StagehandLook(val t: String = "stagehandLook")

@Serializable
data class StagehandPress(val request: Int, val name: String, val t: String = "stagehandPress")

@Serializable
data class StagehandResult(val request: Int, val ok: Boolean = false, val text: String? = null)

@Serializable
data class StagehandState(val running: Boolean = false, val lights: Boolean = false, val screens: Boolean = false, val everythingOff: Boolean = false, val on: Boolean = running)

fun pcUnderstandsStagehand(pcApp: String?) = pcAppAtLeast(pcApp, 2, 23)
