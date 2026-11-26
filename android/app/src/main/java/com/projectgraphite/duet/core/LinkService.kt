package com.projectgraphite.duet.core

import android.app.Notification
import android.app.NotificationManager
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.projectgraphite.duet.link
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch

class LinkService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    @Volatile private lateinit var notification: Notification

    override fun onCreate() {
        super.onCreate()
        val link = link
        notification = DuetNotifications.link(this, null, emptyList(), link.preferences.disconnected.state.value, false)
        foreground(0)
        link.start(::foreground)
        scope.launch {
            combine(link.connectedPc, link.ongoing, link.preferences.disconnected.state, link.connectedOverBluetooth) { pc, ongoing, disconnected, overBluetooth ->
                DuetNotifications.link(this@LinkService, pc?.name, ongoing, disconnected, overBluetooth)
            }.collect {
                notification = it
                getSystemService(NotificationManager::class.java).notify(DuetNotifications.LINK_ID, it)
            }
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        intent?.let(link::perform)
        return START_STICKY
    }

    override fun onDestroy() {
        scope.cancel()
        link.stop()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?) = null

    private fun foreground(types: Int) = ServiceCompat.startForeground(
        this, DuetNotifications.LINK_ID, notification,
        types or if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE else 0
    )

    companion object {
        const val NOT_CONNECTED = "Duet isn't connected to a PC"
        fun start(context: Context) = ContextCompat.startForegroundService(context, Intent(context, LinkService::class.java))

        fun stop(context: Context) = context.stopService(Intent(context, LinkService::class.java))
    }
}
