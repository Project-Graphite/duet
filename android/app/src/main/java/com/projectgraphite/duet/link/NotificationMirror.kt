package com.projectgraphite.duet.link

import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.media.MediaFeature
import com.projectgraphite.duet.feature.notifications.NotificationsFeature

class NotificationMirror : NotificationListenerService() {
    override fun onListenerConnected() {
        feature<NotificationsFeature>().listener = this
        feature<MediaFeature>().listening()
    }

    override fun onListenerDisconnected() {
        feature<NotificationsFeature>().listener = null
        feature<MediaFeature>().stoppedListening()
    }

    override fun onNotificationPosted(notification: StatusBarNotification) = feature<NotificationsFeature>().mirrorPosted(notification)

    override fun onNotificationRemoved(notification: StatusBarNotification) = feature<NotificationsFeature>().mirrorRemoved(notification)
}