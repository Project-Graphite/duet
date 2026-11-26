package com.projectgraphite.duet.feature.notifications

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

@Serializable
data class NotificationPosted(
    val key: String,
    @SerialName("package") val packageName: String,
    val app: String,
    val title: String,
    val text: String,
    val time: Long,
    val t: String = "notification",
)

@Serializable
data class NotificationRemoved(val key: String, val t: String = "notificationRemoved")
