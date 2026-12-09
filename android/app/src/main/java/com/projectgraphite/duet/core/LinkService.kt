package com.projectgraphite.duet.core

import android.app.Activity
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
import kotlinx.coroutines.flow.distinctUntilChangedBy
import kotlinx.coroutines.launch

class LinkService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    @Volatile private lateinit var notification: Notification

    override fun onCreate() {
        super.onCreate()
        val link = link
        notification = DuetNotifications.link(this, link.status.value, null, emptyList(), emptyList())
        foreground(0)
        link.start(::foreground)
        scope.launch {
            combine(link.status, link.connectedPc, link.ongoing, link.quickAction) { status, pc, ongoing, quick ->
                DuetNotifications.link(this@LinkService, status, pc?.name, ongoing, listOfNotNull(quick?.takeIf { action -> ongoing.none { it.stopAction == action.shownBy } }))
            }.distinctUntilChangedBy {
                listOf(it.extras.getCharSequence(Notification.EXTRA_TITLE)?.toString(), it.extras.getCharSequence(Notification.EXTRA_TEXT)?.toString(), it.contentIntent, it.actions?.map { action -> action.title.toString() })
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
        const val NOT_CONNECTED = "Not connected to your PC"
        private val visibleUi = mutableSetOf<Activity>()

        fun showUi(activity: Activity) {
            if (visibleUi.add(activity)) start(activity)
        }

        fun hideUi(activity: Activity) {
            if (visibleUi.remove(activity) && visibleUi.isEmpty() && !activity.isChangingConfigurations &&
                !activity.link.preferences.stayAvailable.state.value
            ) stop(activity)
        }

        fun start(context: Context) = ContextCompat.startForegroundService(context, Intent(context, LinkService::class.java))

        fun stop(context: Context) = context.stopService(Intent(context, LinkService::class.java))
    }
}
