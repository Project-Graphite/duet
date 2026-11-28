package com.projectgraphite.duet.feature.storage

import kotlinx.serialization.Serializable

@Serializable
data class FsList(val request: Int, val path: String, val limit: Int = 500, val cursor: String? = null)

@Serializable
data class FsEntry(val name: String, val dir: Boolean, val size: Long, val modified: Long)

@Serializable
data class FsListing(val request: Int, val path: String, val items: List<FsEntry>, val error: String? = null, val next: String? = null, val t: String = "fsListing")

@Serializable
data class FsRename(val request: Int, val path: String, val name: String)

@Serializable
data class FsDelete(val request: Int, val path: String)

@Serializable
data class FsMkdir(val request: Int, val path: String, val name: String)

@Serializable
data class FsResult(val request: Int, val error: String?, val ok: Boolean = error == null, val t: String = "fsResult")

@Serializable
data class FsGet(val path: String)

@Serializable
data class FsPut(val path: String, val size: Long)

@Serializable
data class FsSaved(val t: String = "fsSaved")
