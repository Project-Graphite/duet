package com.projectgraphite.duet.feature.photos

import kotlinx.serialization.Serializable

@Serializable
data class PhotosRequest(val request: Int, val cursor: String? = null, val limit: Int = 60)

@Serializable
data class Photo(val id: String, val date: Long, val width: Int, val height: Int, val mime: String, val size: Long, val screenshot: Boolean)

@Serializable
data class PhotoList(val request: Int, val items: List<Photo>, val next: String? = null, val error: String? = null, val t: String = "photoList")

@Serializable
data class PhotoNew(val id: String, val screenshot: Boolean, val t: String = "photoNew")

@Serializable
data class PhotoDelete(val request: Int, val id: String)

@Serializable
data class PhotoResult(val request: Int, val ok: Boolean, val error: String? = null, val confirm: Boolean = false, val t: String = "photoResult")

@Serializable
data class MediaGet(val id: String, val variant: String)