package com.projectgraphite.duet

import android.app.Application
import android.content.Context
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.battery.BatteryFeature
import com.projectgraphite.duet.feature.camera.CameraFeature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.feature.notifications.NotificationsFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.feature.streaming.StreamingFeature
import com.projectgraphite.duet.feature.wirelessdebugging.WirelessDebuggingFeature

class DuetApp : Application() {
    val link: Link by lazy {
        Link(this) { host ->
            listOf(
                BatteryFeature(host),
                WirelessDebuggingFeature(host),
                RingFeature(host),
                CameraFeature(host),
                StreamingFeature(host),
                NotificationsFeature(host),
                FilesFeature(host),
                ClipboardFeature(host),
            )
        }
    }

    override fun onCreate() {
        super.onCreate()
        DuetNotifications.createChannels(this)
    }
}

val Context.link: Link get() = (applicationContext as DuetApp).link

inline fun <reified T : Feature> Context.feature(): T = link.features.filterIsInstance<T>().first()
