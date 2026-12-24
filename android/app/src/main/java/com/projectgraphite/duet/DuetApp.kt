package com.projectgraphite.duet

import android.app.Application
import android.content.Context
import com.projectgraphite.duet.core.AppLock
import com.projectgraphite.duet.core.FeatureChoice
import com.projectgraphite.duet.core.Composition
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.Offered
import com.projectgraphite.duet.core.WirelessDebuggingRequests
import com.projectgraphite.duet.core.WirelessSettingsOwner
import com.projectgraphite.duet.core.offer
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.apps.AppsFeature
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
import com.projectgraphite.duet.feature.stagehand.StagehandFeature
import com.projectgraphite.duet.feature.screen.ScreenTileService
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.feature.media.MediaFeature
import com.projectgraphite.duet.feature.status.StatusFeature
import com.projectgraphite.duet.feature.photos.PhotosFeature
import com.projectgraphite.duet.feature.messages.MessagesFeature
import com.projectgraphite.duet.feature.calls.CallsFeature
import com.projectgraphite.duet.feature.storage.StorageFeature
import com.projectgraphite.duet.link.AudioTileService
import com.projectgraphite.duet.link.ClipboardTileService
import com.projectgraphite.duet.link.PcScreenTileService
import com.projectgraphite.duet.R
import com.projectgraphite.duet.link.EverythingOffTileService
import com.projectgraphite.duet.link.RingTileService
import com.projectgraphite.duet.widget.PcMediaWidgetReceiver
import com.projectgraphite.duet.widget.WidgetUpdates
import com.projectgraphite.duet.ui.ShareActivity

class DuetApp : Application() {
    val link: Link by lazy {
        Link(this, ShareActivity::class.java) { host ->
            val screen = FeatureChoice("screen", R.string.choice_screen, listOf(ScreenTileService::class.java))
            val pcScreen = FeatureChoice("pcScreen", R.string.choice_pc_screen, listOf(PcScreenTileService::class.java))
            val audio = FeatureChoice("audio", R.string.choice_audio, listOf(AudioTileService::class.java))
            val media = FeatureChoice("media", R.string.choice_media)
            val camera = FeatureChoice("camera", R.string.choice_camera)
            val messages = FeatureChoice("messages", R.string.choice_messages)
            val calls = FeatureChoice("calls", R.string.choice_calls)
            val notifications = FeatureChoice("notifications", R.string.choice_notifications)
            val photos = FeatureChoice("photos", R.string.choice_photos)
            val files = FeatureChoice("files", R.string.choice_files, listOf(ShareActivity::class.java))
            val clipboard = FeatureChoice("clipboard", R.string.choice_clipboard, listOf(ShareActivity::class.java, CopyToPcActivity::class.java, ClipboardTileService::class.java))
            val ring = FeatureChoice("ring", R.string.choice_ring, listOf(RingTileService::class.java))
            val dnd = FeatureChoice("dnd", R.string.choice_dnd)
            val pcRemote = FeatureChoice("pcRemote", R.string.choice_pc_remote, listOf(OpenOnPcActivity::class.java, PcMediaWidgetReceiver::class.java, EverythingOffTileService::class.java))
            val agents = FeatureChoice("agents", R.string.choice_agents)
            val apps = FeatureChoice("apps", R.string.choice_apps)
            val wirelessRequests = WirelessDebuggingRequests(host)
            val phoneAudio = audio.offer(host) { AudioFeature(it) }
            val mirroring = notifications.offer(host) { NotificationsFeature(it) }
            val grants = GrantsFeature(host)
            Composition(
                listOf(screen, pcScreen, audio, media, camera, messages, calls, notifications, photos, files, clipboard, ring, dnd, pcRemote, agents, apps),
                listOf(
                    Offered(BatteryFeature(host)),
                    pcScreen.offer(host) { PcScreenFeature(it, phoneAudio.feature.state) },
                    screen.offer(host) { ScreenFeature(it, grants::sendGrants, wirelessRequests::allowed) },
                    phoneAudio,
                    camera.offer(host) { CameraFeature(it) },
                    media.offer(host) { MediaFeature(it, mirroring.feature.accessNeed) },
                    Offered(InfoFeature(host)),
                    files.offer(host) { FilesFeature(it) },
                    clipboard.offer(host) { ClipboardFeature(it) },
                    mirroring,
                    ring.offer(host) { RingFeature(it) },
                    pcRemote.offer(host) { PcRemoteFeature(it) },
                    pcRemote.offer(host) { StagehandFeature(it) },
                    Offered(grants),
                    Offered(ControlFeature(host)),
                    agents.offer(host) { BeaconFeature(it) },
                    Offered(UpdatesFeature(host)),
                    dnd.offer(host) { StatusFeature(it) },
                    photos.offer(host) { PhotosFeature(it) },
                    messages.offer(host) { MessagesFeature(it) },
                    calls.offer(host) { CallsFeature(it) },
                    files.offer(host) { StorageFeature(it) },
                    apps.offer(host) { AppsFeature(it) },
                    Offered(wirelessRequests),
                ),
            )
        }.also { WidgetUpdates.watch(this, it) }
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
