package com.projectgraphite.duet.link

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.projectgraphite.duet.link

class ActionReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val link = context.link
        when (intent.action) {
            ACCEPT_PAIRING -> link.decidePairing(true)
            DECLINE_PAIRING -> link.decidePairing(false)
            STOP_STREAM -> link.requestStream("stop")
            STOP_RING -> link.stopRinging()
            DISCONNECT -> link.disconnect()
            CONNECT -> link.connect()
        }
    }

    companion object {
        const val DISCONNECT = "com.projectgraphite.duet.DISCONNECT"
        const val CONNECT = "com.projectgraphite.duet.CONNECT"
        const val ACCEPT_PAIRING = "com.projectgraphite.duet.ACCEPT_PAIRING"
        const val DECLINE_PAIRING = "com.projectgraphite.duet.DECLINE_PAIRING"
        const val STOP_STREAM = "com.projectgraphite.duet.STOP_STREAM"
        const val STOP_RING = "com.projectgraphite.duet.STOP_RING"

        fun intent(context: Context, action: String): PendingIntent = PendingIntent.getBroadcast(
            context, action.hashCode(), Intent(context, ActionReceiver::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE
        )
    }
}

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val startsLink = intent.action == Intent.ACTION_BOOT_COMPLETED || intent.action == Intent.ACTION_MY_PACKAGE_REPLACED
        if (startsLink && context.link.preferences.stayAvailable.value) LinkService.start(context)
    }
}
