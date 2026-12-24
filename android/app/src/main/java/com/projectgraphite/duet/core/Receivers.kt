package com.projectgraphite.duet.core

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.projectgraphite.duet.link

class ActionReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val link = context.link
        when (intent.action) {
            ACCEPT_PAIRING -> link.pairing.decide(true)
            DECLINE_PAIRING -> link.pairing.decide(false)
            DISCONNECT -> link.disconnect()
            CONNECT -> link.connect()
            else -> link.perform(intent)
        }
    }

    companion object {
        const val DISCONNECT = "com.projectgraphite.duet.DISCONNECT"
        const val CONNECT = "com.projectgraphite.duet.CONNECT"
        const val ACCEPT_PAIRING = "com.projectgraphite.duet.ACCEPT_PAIRING"
        const val DECLINE_PAIRING = "com.projectgraphite.duet.DECLINE_PAIRING"

        fun intent(context: Context, action: String): PendingIntent = PendingIntent.getBroadcast(
            context, 0, Intent(context, ActionReceiver::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE
        )
    }
}

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val startsLink = intent.action == Intent.ACTION_BOOT_COMPLETED || intent.action == Intent.ACTION_MY_PACKAGE_REPLACED
        if (!startsLink || !context.link.preferences.stayAvailable.state.value) return
        try {
            LinkService.start(context)
        } catch (_: IllegalStateException) {
            DuetNotifications.showStartRefused(context)
        }
    }
}
