package com.projectgraphite.duet.feature.files

import kotlinx.serialization.Serializable

@Serializable
data class FileOffer(val id: String, val name: String, val size: Long, val mime: String, val t: String = "fileOffer")

@Serializable
data class FileReceived(val id: String)

@Serializable
data class FileGet(val pcId: String, val token: String, val id: String)

@Serializable
data class FilePut(val pcId: String, val token: String, val name: String, val size: Long, val mime: String = "application/octet-stream")

@Serializable
data class FileSaved(val name: String, val t: String = "fileSaved")

@Serializable
data class Transfer(val name: String, val sent: Boolean, val at: Long, val uri: String?)
