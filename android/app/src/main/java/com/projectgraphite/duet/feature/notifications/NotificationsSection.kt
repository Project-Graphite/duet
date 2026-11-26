package com.projectgraphite.duet.feature.notifications

import android.content.Intent
import android.provider.Settings
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.core.app.NotificationManagerCompat
import com.projectgraphite.duet.core.BooleanPreference
import com.projectgraphite.duet.ui.ChecklistRow
import com.projectgraphite.duet.ui.SettingRow

@Composable
fun NotificationAccessRow(resumeCount: Int) {
    val context = LocalContext.current
    val notificationAccess = remember(resumeCount) { NotificationManagerCompat.getEnabledListenerPackages(context).contains(context.packageName) }
    ChecklistRow("Notification access", "Lets Duet show your phone's notifications on the PC", notificationAccess, "Open") {
        context.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
    }
}

@Composable
fun MirrorNotificationsRow(mirrorNotifications: BooleanPreference) {
    val checked by mirrorNotifications.state.collectAsState()
    SettingRow("Mirror notifications", "Sends new notifications to your PC", checked) { mirrorNotifications.set(it) }
}
