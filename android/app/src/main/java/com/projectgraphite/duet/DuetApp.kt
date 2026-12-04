package com.projectgraphite.duet

import android.app.Application
import android.content.Context
import com.projectgraphite.duet.core.AppLock
import com.projectgraphite.duet.core.FeatureChoice
import com.projectgraphite.duet.core.Composition
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.Offered
import com.projectgraphite.duet.core.offer
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.audio.AudioFeature
import com.projectgraphite.duet.feature.battery.BatteryFeature
import com.projectgraphite.duet.feature.beacon.BeaconFeature
import com.projectgraphite.duet.feature.camera.CameraFeature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
import com.projectgraphite.duet.feature.clipboard.CopyToPcActivity
import com.projectgraphite.duet.feature.control.ControlFeature
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.feature.grants.GrantsFeature
import com.projectgraphite.duet.feature.info.InfoFeature
import com.projectgraphite.duet.feature.notifications.NotificationsFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.pcremote.OpenOnPcActivity
import com.projectgraphite.duet.feature.pcremote.PcRemoteFeature
import com.projectgraphite.duet.feature.screen.ScreenFeature
import com.projectgraphite.duet.feature.screen.ScreenTileService
import com.projectgraphite.duet.feature.screen.WirelessSettingsOwner
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.feature.media.MediaFeature
import com.projectgraphite.duet.feature.status.StatusFeature
import com.projectgraphite.duet.feature.photos.PhotosFeature
import com.projectgraphite.duet.feature.messages.MessagesFeature
import com.projectgraphite.duet.feature.calls.CallsFeature
import com.projectgraphite.duet.feature.storage.StorageFeature
import com.projectgraphite.duet.link.AudioTileService
import com.projectgraphite.duet.ui.ShareActivity

class DuetApp : Application() {
    val link: Link by lazy {
        Link(this) { host ->
            val screen = FeatureChoice("screen", "Phone screen", listOf(ScreenTileService::class.java))
            val pcScreen = FeatureChoice("pcScreen", "PC screen")
            val audio = FeatureChoice("audio", "Phone audio", listOf(AudioTileService::class.java))
            val media = FeatureChoice("media", "Phone media")
            val camera = FeatureChoice("camera", "Camera")
            val messages = FeatureChoice("messages", "Messages")
            val calls = FeatureChoice("calls", "Calls")
            val notifications = FeatureChoice("notifications", "Notifications")
            val photos = FeatureChoice("photos", "Photos")
            val files = FeatureChoice("files", "Files", listOf(ShareActivity::class.java))
            val clipboard = FeatureChoice("clipboard", "Clipboard", listOf(ShareActivity::class.java, CopyToPcActivity::class.java))
            val ring = FeatureChoice("ring", "Find & lock")
            val dnd = FeatureChoice("dnd", "Status and Do Not Disturb")
            val pcRemote = FeatureChoice("pcRemote", "PC media and Open on PC", listOf(OpenOnPcActivity::class.java))
            val agents = FeatureChoice("agents", "Agents")
            val phoneAudio = audio.offer(host) { AudioFeature(it) }
            Composition(
                listOf(screen, pcScreen, audio, media, camera, messages, calls, notifications, photos, files, clipboard, ring, dnd, pcRemote, agents),
                listOf(
                    Offered(BatteryFeature(host)),
                    pcScreen.offer(host) { PcScreenFeature(it, phoneAudio.feature.state) },
                    screen.offer(host) { ScreenFeature(it) },
                    phoneAudio,
                    camera.offer(host) { CameraFeature(it) },
                    media.offer(host) { MediaFeature(it) },
                    Offered(InfoFeature(host)),
                    files.offer(host) { FilesFeature(it) },
                    clipboard.offer(host) { ClipboardFeature(it) },
                    notifications.offer(host) { NotificationsFeature(it) },
                    ring.offer(host) { RingFeature(it) },
                    pcRemote.offer(host) { PcRemoteFeature(it) },
                    Offered(GrantsFeature(host)),
                    Offered(ControlFeature(host)),
                    agents.offer(host) { BeaconFeature(it) },
                    Offered(UpdatesFeature(host)),
                    dnd.offer(host) { StatusFeature(it) },
                    photos.offer(host) { PhotosFeature(it) },
                    messages.offer(host) { MessagesFeature(it) },
                    calls.offer(host) { CallsFeature(it) },
                    files.offer(host) { StorageFeature(it) },
                ),
            )
        }
    }

    val lock = AppLock { link.preferences.appLock }

    override fun onCreate() {
        super.onCreate()
        registerActivityLifecycleCallbacks(lock)
        DuetNotifications.createChannels(this)
        WirelessSettingsOwner.of(this).restoreIfNeeded()
    }
}

val Context.link: Link get() = (applicationContext as DuetApp).link

inline fun <reified T : Feature> Context.feature(): T = link.features.filterIsInstance<T>().first()
