package com.projectgraphite.duet.feature.audio

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.NEEDS_LOCAL
import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.media.AudioManager
import android.media.projection.MediaProjection
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.content.edit
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.toggle
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickState
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.util.concurrent.atomic.AtomicBoolean

class AudioFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val wake = Channel<Unit>(Channel.CONFLATED)
    private val busy = AtomicBoolean()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var current: Stream? = null
    private val audio = context.getSystemService(AudioManager::class.java)
    private val volumes = context.getSharedPreferences("audio", Context.MODE_PRIVATE)

    private val _state = MutableStateFlow(AudioState("idle"))
    val state: StateFlow<AudioState> = _state.asStateFlow()

    private val _waitingForPermission = MutableStateFlow(false)
    val waitingForPermission: StateFlow<Boolean> = _waitingForPermission.asStateFlow()

    override val streamTypes = setOf("audio")
    override val messageTypes = setOf("audioState")
    override val actions = setOf(STOP_AUDIO, START_AUDIO)
    override val module = Module("audio", "Audio", DuetIcons.speaker)
    override val quickActions = listOf(QuickAction("audio", "Play audio", STOP_AUDIO, needsLocal = true) { ActionReceiver.intent(it, START_AUDIO) })

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it.state == "on") Ongoing({ pcName -> if (it.via == "bluetooth") "Playing audio on $pcName over Bluetooth" else "Playing audio on $pcName" }, "Stop audio", STOP_AUDIO)
        else null
    }


    override fun start(scope: CoroutineScope) {
        this.scope = scope
        host.preferences.takeLegacy("silenceWhilePlaying")?.let { host.settings.change(SILENCE, JsonPrimitive(it)) }
        restoreVolume(lastChance = true)
        scope.launch {
            combine(host.status, state) { _, _ -> }
                .collect { TileService.requestListeningState(context, ComponentName(context, TILE_SERVICE)) }
        }
    }

    override fun stop() {
        scope = null
    }

    override fun refresh() {
        wake.trySend(Unit)
        if (!busy.get()) restoreVolume(lastChance = true)
    }

    override fun connected(route: RouteKind) {
        if (route == RouteKind.Relay) disconnected()
    }

    override fun disconnected() {
        _state.value = AudioState("idle")
    }

    override fun receive(type: String, body: JsonObject) {
        if (host.connectedRoute.value != RouteKind.Relay) _state.value = body.decode()
    }

    override fun perform(intent: Intent) = request(intent.action == START_AUDIO)

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit = { serve(it) }

    override val settings = listOf(
        pick("audio.over", "Play audio over", choice("wifi", "Wi-Fi"), choice("wifi", "Wi-Fi"), choice("bluetooth", "Bluetooth")),
        toggle(SILENCE, "Silence the phone while the PC plays", Owner.Phone, true),
    )

    override val home: Flow<FeatureHome> = combine(state, waitingForPermission, host.status) { audio, waiting, link ->
        FeatureHome(
            card = when {
                link.away -> FeatureCard("Audio", NEEDS_LOCAL)
                audio.state == "on" -> FeatureCard("Audio", if (audio.via == "bluetooth") "Playing over Bluetooth" else "Playing", Tone.Live, listOf(HomeAction("Stop", done = "Stopped") { request(false) }))
                audio.state == "connecting" -> FeatureCard("Audio", "Connecting…", Tone.Waiting, listOf(HomeAction("Cancel") { request(false) }))
                else -> FeatureCard(
                    "Audio",
                    when {
                        audio.error != null -> "Didn't start"
                        link.state != LinkState.Connected -> "Not connected"
                        else -> "Ready"
                    },
                    if (audio.error != null) Tone.Trouble else Tone.Calm,
                    listOf(HomeAction("Play audio", link.unavailable, "Starting…") { request(true) }),
                    when (audio.error) {
                        null -> null
                        "bluetooth-unavailable" -> "Pair the phone with the PC in Bluetooth settings."
                        "needs-wifi" -> "Needs Wi-Fi on both devices."
                        "declined" -> "Not confirmed on the phone."
                        "timeout" -> "Nobody confirmed in time."
                        else -> "Something failed. Try again."
                    },
                )
            },
            quick = listOf(
                Quick(
                    "Play audio", DuetIcons.speaker,
                    when (audio.state.takeUnless { link.away }) {
                        "on" -> QuickState.On
                        "connecting" -> QuickState.Busy
                        else -> QuickState.Off
                    },
                    if (link.away || audio.state != "on") link.localUnavailable else null,
                ) { request(audio.state != "on" && audio.state != "connecting") },
            ),
            needs = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                listOf(Need("Audio", "Lets your PC play this phone's sound.", listOf(Manifest.permission.RECORD_AUDIO), onFirstUse = true, wanted = waiting))
            } else {
                emptyList()
            },
        )
    }
    fun request(on: Boolean) {
        if (host.connectedRoute.value == RouteKind.Relay) return host.feedback(NEEDS_LOCAL)
        if (!on) current?.let { stream -> scope?.launch { stream.stop("Stop audio on the phone") } }
        host.post(AudioRequest(on))
    }

    fun onTileClick() {
        if (host.status.value.state == LinkState.Connected) request(state.value.state == "idle")
    }

    fun showOn(tile: Tile) {
        val link = host.status.value
        val connected = link.state == LinkState.Connected
        val audio = state.value.state
        tile.state = when {
            !connected || link.away -> Tile.STATE_UNAVAILABLE
            audio == "idle" -> Tile.STATE_INACTIVE
            else -> Tile.STATE_ACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = when {
                link.away -> NEEDS_LOCAL
                !connected -> link.label
                audio == "on" -> "Playing"
                audio == "connecting" -> "Connecting…"
                else -> "Ready"
            }
        }
        tile.updateTile()
    }

    private suspend fun serve(stream: Stream) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return stream.reject("unavailable")
        if (!busy.compareAndSet(false, true)) return stream.reject("busy")
        current = stream
        var session: AudioSession? = null
        try {
            coroutineScope {
                launch {
                    var projection: MediaProjection? = null
                    val granted = withTimeoutOrNull(START_TIMEOUT_MILLIS) {
                        host.disclosure.await(stream)
                        awaitPermission(stream)
                        projection = host.capture.acquire(this@AudioFeature, "Your PC wants to play your audio", stream::pending) {
                            scope?.launch { stream.end("capture-lost", "Android stopped the audio capture") }
                        }
                        projection != null
                    }
                    when (granted) {
                        null -> stream.reject("timeout")
                        false -> stream.reject("declined")
                        true -> {
                            restoreVolume(lastChance = true)
                            if (host.settings.isOn(SILENCE)) silencePhone()
                            try {
                                AudioSession(stream, projection!!).also { session = it }.run()
                            } finally {
                                restoreVolume(lastChance = false)
                            }
                        }
                    }
                }
                try {
                    stream.controls { _, _ -> }
                } finally {
                    session?.close()
                    coroutineContext.cancelChildren()
                }
            }
        } finally {
            _waitingForPermission.value = false
            notifications.cancel(REQUEST_ID)
            host.capture.release(this)
            Log.i(LOG_TAG, "Audio stream torn down: playback capture stopped, capture released")
            current = null
            busy.set(false)
        }
    }

    private fun silencePhone() {
        volumes.edit(commit = true) { putInt(SILENCED_FROM, audio.getStreamVolume(AudioManager.STREAM_MUSIC)) }
        audio.setStreamVolume(AudioManager.STREAM_MUSIC, 0, 0)
    }

    @Synchronized
    private fun restoreVolume(lastChance: Boolean) {
        val previous = volumes.getInt(SILENCED_FROM, -1).takeIf { it >= 0 } ?: return
        val silent = audio.getStreamVolume(AudioManager.STREAM_MUSIC) == 0
        if (silent) audio.setStreamVolume(AudioManager.STREAM_MUSIC, previous, 0)
        if (silent || lastChance) volumes.edit(commit = true) { remove(SILENCED_FROM) }
    }

    private suspend fun awaitPermission(stream: Stream) {
        wake.tryReceive()
        while (context.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            _waitingForPermission.value = true
            stream.pending("permission")
            notifications.show(
                REQUEST_ID,
                NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
                    .setSmallIcon(R.drawable.ic_stat_duet)
                    .setContentTitle("Allow audio for your PC")
                    .setContentText("Tap to open Duet and allow audio recording")
                    .setPriority(NotificationCompat.PRIORITY_HIGH)
                    .setCategory(NotificationCompat.CATEGORY_STATUS)
                    .setContentIntent(DuetNotifications.openApp(context))
                    .setAutoCancel(true)
                    .setTimeoutAfter(START_TIMEOUT_MILLIS)
                    .build(),
            )
            wake.receive()
        }
        _waitingForPermission.value = false
        notifications.cancel(REQUEST_ID)
    }

    private companion object {
        const val STOP_AUDIO = "com.projectgraphite.duet.STOP_AUDIO"
        const val START_AUDIO = "com.projectgraphite.duet.START_AUDIO"
        const val SILENCE = "audio.silencePhone"
        const val REQUEST_ID = 1
        const val START_TIMEOUT_MILLIS = 60_000L
        const val SILENCED_FROM = "silencedFrom"
        const val TILE_SERVICE = "com.projectgraphite.duet.link.AudioTileService"
    }
}
