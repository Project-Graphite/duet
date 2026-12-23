package com.projectgraphite.duet.core

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import androidx.annotation.StringRes
import com.projectgraphite.duet.R
import com.projectgraphite.duet.link

enum class PopupKind(val id: String, @StringRes val title: Int, val quiet: Int = NotificationManager.IMPORTANCE_DEFAULT, val silent: Boolean = false) {
    Requests("requests", R.string.popup_requests),
    Pairing("pairing", R.string.popup_pairing),
    Ringing("ringing", R.string.popup_ringing, silent = true),
    Agents("agents", R.string.popup_agents),
    Files("files", R.string.popup_files),
    Photos("photos", R.string.popup_photos),
    Updates("updates", R.string.popup_updates, NotificationManager.IMPORTANCE_LOW),
}

fun popupChannel(kind: PopupKind, popup: Boolean) = kind.id + if (popup) ".popup" else ".quiet"

object Popups {
    private val RETIRED = listOf("pairing", "capture", "audio", "camera", "agents", "files", "photos", "ringing", "updates")

    fun create(context: Context) {
        val manager = context.getSystemService(NotificationManager::class.java)
        RETIRED.forEach(manager::deleteNotificationChannel)
        manager.createNotificationChannels((PopupKind.entries - PopupKind.Agents).flatMap { channels(context, it) })
    }

    fun offer(context: Context, kind: PopupKind, on: Boolean) {
        val manager = context.getSystemService(NotificationManager::class.java)
        channels(context, kind).let { channels ->
            if (on) manager.createNotificationChannels(channels) else channels.forEach { manager.deleteNotificationChannel(it.id) }
        }
    }

    private fun channels(context: Context, kind: PopupKind) = listOf(
        NotificationChannel(popupChannel(kind, false), context.getString(kind.title), kind.quiet),
        NotificationChannel(popupChannel(kind, true), context.getString(R.string.popup_channel_popup, context.getString(kind.title)), NotificationManager.IMPORTANCE_HIGH),
    ).onEach { if (kind.silent) it.setSound(null, null) }

    fun shown(preferences: AppPreferences, kind: PopupKind) = preferences.flag("popup.${kind.id}", false)

    fun channel(context: Context, kind: PopupKind) = popupChannel(kind, shown(context.link.preferences, kind).state.value)
}
