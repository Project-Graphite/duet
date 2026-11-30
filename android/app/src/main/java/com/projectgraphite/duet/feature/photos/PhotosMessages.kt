@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.feature.photos

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.Serializable

const val PHOTO_KIND_IMAGE = "image"
const val PHOTO_KIND_VIDEO = "video"

@Serializable
data class PhotosRequest(val request: Int, val cursor: String? = null, val limit: Int = 60)

@Serializable
data class Photo(
    val id: String,
    val date: Long,
    val width: Int,
    val height: Int,
    val mime: String,
    val size: Long,
    val screenshot: Boolean,
    val kind: String = PHOTO_KIND_IMAGE,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val durationMs: Long? = null,
)

@Serializable
data class PhotoList(val request: Int, val items: List<Photo>, val next: String? = null, val error: String? = null, val t: String = "photoList")

@Serializable
data class PhotoNew(
    val id: String,
    val screenshot: Boolean,
    val kind: String = PHOTO_KIND_IMAGE,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val durationMs: Long? = null,
    val t: String = "photoNew",
)

@Serializable
data class PhotoDelete(val request: Int, val id: String)

@Serializable
data class PhotoResult(val request: Int, val ok: Boolean, val error: String? = null, val confirm: Boolean = false, val t: String = "photoResult")

@Serializable
data class MediaGet(val id: String, val variant: String)
