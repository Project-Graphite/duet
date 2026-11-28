package com.projectgraphite.duet.core

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import com.projectgraphite.duet.link

enum class PopupKind(val id: String, val title: String, val quiet: Int = NotificationManager.IMPORTANCE_DEFAULT, val silent: Boolean = false) {
    Requests("requests", "Screen, audio and camera requests"),
    Pairing("pairing", "Pairing requests"),
    Ringing("ringing", "This phone ringing", silent = true),
    Agents("agents", "Claude agents"),
    Files("files", "Received files"),
    Photos("photos", "Photo requests"),
    Updates("updates", "Updates", NotificationManager.IMPORTANCE_LOW),
}

fun popupChannel(kind: PopupKind, popup: Boolean) = kind.id + if (popup) ".popup" else ".quiet"

object Popups {
    private val RETIRED = listOf("pairing", "capture", "audio", "camera", "agents", "files", "photos", "ringing", "updates")

    fun create(context: Context) {
        val manager = context.getSystemService(NotificationManager::class.java)
        RETIRED.forEach(manager::deleteNotificationChannel)
        manager.createNotificationChannels(
            PopupKind.entries.flatMap { kind ->
                listOf(
                    NotificationChannel(popupChannel(kind, false), kind.title, kind.quiet),
                    NotificationChannel(popupChannel(kind, true), "${kind.title} (pop-up)", NotificationManager.IMPORTANCE_HIGH),
                ).onEach { if (kind.silent) it.setSound(null, null) }
            },
        )
    }

    fun shown(preferences: AppPreferences, kind: PopupKind) = preferences.flag("popup.${kind.id}", false)

    fun channel(context: Context, kind: PopupKind) = popupChannel(kind, shown(context.link.preferences, kind).state.value)
}
