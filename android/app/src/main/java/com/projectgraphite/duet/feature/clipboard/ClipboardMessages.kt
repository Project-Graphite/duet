package com.projectgraphite.duet.feature.clipboard

import kotlinx.serialization.Serializable

@Serializable
data class Clipboard(val text: String, val t: String = "clipboard")
