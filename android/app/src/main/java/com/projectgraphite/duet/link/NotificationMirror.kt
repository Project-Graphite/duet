package com.projectgraphite.duet.link

import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import com.projectgraphite.duet.link

class NotificationMirror : NotificationListenerService() {
    override fun onNotificationPosted(notification: StatusBarNotification) = link.mirrorPosted(notification)

    override fun onNotificationRemoved(notification: StatusBarNotification) = link.mirrorRemoved(notification)
}
