package com.projectgraphite.duet

import android.app.Application
import android.content.Context
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.audio.AudioFeature
import com.projectgraphite.duet.feature.battery.BatteryFeature
import com.projectgraphite.duet.feature.beacon.BeaconFeature
import com.projectgraphite.duet.feature.camera.CameraFeature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
import com.projectgraphite.duet.feature.control.ControlFeature
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.feature.grants.GrantsFeature
import com.projectgraphite.duet.feature.info.InfoFeature
import com.projectgraphite.duet.feature.notifications.NotificationsFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.pcremote.PcRemoteFeature
import com.projectgraphite.duet.feature.screen.ScreenFeature
import com.projectgraphite.duet.feature.screen.WirelessSettingsOwner
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.feature.media.MediaFeature
import com.projectgraphite.duet.feature.status.StatusFeature
import com.projectgraphite.duet.feature.photos.PhotosFeature
import com.projectgraphite.duet.feature.messages.MessagesFeature
import com.projectgraphite.duet.feature.calls.CallsFeature
import com.projectgraphite.duet.feature.storage.StorageFeature

class DuetApp : Application() {
    val link: Link by lazy {
        Link(this) { host ->
            val audio = AudioFeature(host)
            listOf(
                BatteryFeature(host),
                PcScreenFeature(host, audio.state),
                ScreenFeature(host),
                audio,
                CameraFeature(host),
                MediaFeature(host),
                InfoFeature(host),
                FilesFeature(host),
                ClipboardFeature(host),
                NotificationsFeature(host),
                RingFeature(host),
                PcRemoteFeature(host),
                GrantsFeature(host),
                ControlFeature(host),
                BeaconFeature(host),
                UpdatesFeature(host),
                StatusFeature(host),
                PhotosFeature(host),
                MessagesFeature(host),
                CallsFeature(host),
                StorageFeature(host),
            )
        }
    }

    override fun onCreate() {
        super.onCreate()
        DuetNotifications.createChannels(this)
        WirelessSettingsOwner.of(this).restoreIfNeeded()
    }
}

val Context.link: Link get() = (applicationContext as DuetApp).link

inline fun <reified T : Feature> Context.feature(): T = link.features.filterIsInstance<T>().first()
