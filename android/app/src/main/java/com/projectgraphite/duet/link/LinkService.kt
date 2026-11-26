package com.projectgraphite.duet.link

import android.app.NotificationManager
import android.app.Service
import android.content.ClipData
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.Uri
import android.os.Build
import android.service.quicksettings.TileService
import android.widget.Toast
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

    override fun onCreate() {
        super.onCreate()
        val link = link
        ServiceCompat.startForeground(
            this, DuetNotifications.LINK_ID, DuetNotifications.link(this, null, StreamStatus(), link.preferences.disconnected.value, false),
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE else 0
        )
        link.start()
        scope.launch {
            combine(link.connectedPc, link.stream, link.preferences.disconnected, link.connectedOverBluetooth) { pc, stream, disconnected, overBluetooth ->
                DuetNotifications.link(this@LinkService, pc?.name, stream, disconnected, overBluetooth)
            }.collect { notification ->
                getSystemService(NotificationManager::class.java).notify(DuetNotifications.LINK_ID, notification)
                TileService.requestListeningState(this@LinkService, ComponentName(this@LinkService, AudioTileService::class.java))
            }
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_OFFER_FILES) {
            val clip = intent.clipData
            val uris = if (clip == null) emptyList() else (0 until clip.itemCount).mapNotNull { clip.getItemAt(it).uri }
            Toast.makeText(this, if (link.offerFiles(uris)) "Sending to your PC" else NOT_CONNECTED, Toast.LENGTH_SHORT).show()
        }
        return START_STICKY
    }

    override fun onDestroy() {
        scope.cancel()
        link.stop()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?) = null

    companion object {
        private const val ACTION_OFFER_FILES = "com.projectgraphite.duet.OFFER_FILES"
        const val NOT_CONNECTED = "Duet isn't connected to a PC"
        fun start(context: Context) = ContextCompat.startForegroundService(context, Intent(context, LinkService::class.java))

        fun stop(context: Context) = context.stopService(Intent(context, LinkService::class.java))

        fun offerFiles(context: Context, uris: List<Uri>) {
            val intent = Intent(context, LinkService::class.java).setAction(ACTION_OFFER_FILES).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            intent.clipData = uris.drop(1).fold(ClipData.newRawUri("files", uris.first())) { clip, uri -> clip.apply { addItem(ClipData.Item(uri)) } }
            context.startService(intent)
        }
    }
}
