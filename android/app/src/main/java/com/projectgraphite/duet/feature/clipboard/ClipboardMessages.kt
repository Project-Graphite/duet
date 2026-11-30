package com.projectgraphite.duet.feature.clipboard

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

@OptIn(ExperimentalSerializationApi::class)
@Serializable
data class Clipboard(
    val text: String,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val manual: Boolean = false,
    @SerialName("private") @EncodeDefault(EncodeDefault.Mode.NEVER) val isPrivate: Boolean = false,
    val t: String = "clipboard",
)

@OptIn(ExperimentalSerializationApi::class)
@Serializable
data class ClipboardImage(
    val png: String,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val manual: Boolean = false,
    @SerialName("private") @EncodeDefault(EncodeDefault.Mode.NEVER) val isPrivate: Boolean = false,
    val t: String = "clipboardImage",
)
