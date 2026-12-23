package com.projectgraphite.duet.feature.notifications

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

@Serializable
data class NotificationButton(val id: String, val title: String, val reply: Boolean)

@Serializable
data class NotificationPosted(
    val key: String,
    @SerialName("package") val packageName: String,
    val app: String,
    val title: String,
    val text: String,
    val time: Long,
    val actions: List<NotificationButton> = emptyList(),
    val icon: String = packageName,
    val conversation: Boolean = false,
    val t: String = "notification",
)

@Serializable
data class CurrentNotifications(val current: List<NotificationPosted>, val t: String = "notifications")

@Serializable
data class NotificationRemoved(val key: String, val t: String = "notificationRemoved")

@Serializable
data class AppIcon(@SerialName("package") val packageName: String, val png: String, val t: String = "appIcon")

@Serializable
data class NotificationAction(val key: String, val action: String, val text: String? = null)

@Serializable
data class NotificationDismiss(val key: String)

@Serializable
data class NotificationApps(val apps: Map<String, String>)