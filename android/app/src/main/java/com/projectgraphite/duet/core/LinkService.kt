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
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.distinctUntilChangedBy
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

suspend fun Flow<Boolean>.whenUnneededFor(millis: Long, stop: () -> Unit) = distinctUntilChanged().collectLatest { needed ->
    if (!needed) {
        delay(millis)
        stop()
    }
}

class LinkService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    @Volatile private lateinit var notification: Notification
    private var lastStart = 0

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
        scope.launch {
            combine(visibleUi, link.preferences.stayAvailable.state, link.busy) { visible, stay, busy -> visible.isNotEmpty() || stay || busy }
                .whenUnneededFor(LINGER_MILLIS) { stopSelf(lastStart) }
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        lastStart = startId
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
        private const val LINGER_MILLIS = 10_000L
        private val visibleUi = MutableStateFlow(emptySet<Activity>())

        fun showUi(activity: Activity) {
            if (activity in visibleUi.value) return
            visibleUi.update { it + activity }
            start(activity)
        }

        fun hideUi(activity: Activity) = visibleUi.update { it - activity }

        fun start(context: Context) = ContextCompat.startForegroundService(context, Intent(context, LinkService::class.java))
    }
}
