package com.projectgraphite.duet.feature.audio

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
import com.projectgraphite.duet.core.CONNECT_FIRST
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Setting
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
import java.util.concurrent.atomic.AtomicBoolean

class AudioFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val wake = Channel<Unit>(Channel.CONFLATED)
    private val busy = AtomicBoolean()
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var current: Stream? = null
    private val silenceWhilePlaying = host.preferences.flag("silenceWhilePlaying", false)
    private val audio = context.getSystemService(AudioManager::class.java)
    private val volumes = context.getSharedPreferences("audio", Context.MODE_PRIVATE)

    private val _state = MutableStateFlow(AudioState("idle"))
    val state: StateFlow<AudioState> = _state.asStateFlow()

    private val _waitingForPermission = MutableStateFlow(false)
    val waitingForPermission: StateFlow<Boolean> = _waitingForPermission.asStateFlow()

    override val streamTypes = setOf("audio")
    override val messageTypes = setOf("audioState")
    override val actions = setOf(STOP_AUDIO)

    override val ongoing: Flow<Ongoing?> = state.map {
        if (it.state == "on") Ongoing({ pcName -> if (it.via == "bluetooth") "Playing audio on $pcName over Bluetooth" else "Playing audio on $pcName" }, "Stop audio", STOP_AUDIO)
        else null
    }

    init {
        context.getSystemService(NotificationManager::class.java)
            .createNotificationChannel(NotificationChannel(REQUESTS_CHANNEL, "Audio requests", NotificationManager.IMPORTANCE_HIGH))
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        restoreVolume(lastChance = true)
        scope.launch {
            combine(host.connectedPc, state) { _, _ -> }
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

    override fun disconnected() {
        _state.value = AudioState("idle")
    }

    override fun receive(type: String, body: JsonObject) {
        _state.value = body.decode()
    }

    override fun perform(intent: Intent) = request(false)

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit = { serve(it) }

    override val home: Flow<FeatureHome> = combine(state, waitingForPermission, host.connectedPc) { audio, waiting, pc ->
        FeatureHome(
            card = FeatureCard(
                title = "Audio",
                status = when {
                    audio.error == "bluetooth-unavailable" -> "Your PC couldn't open Bluetooth audio. Check this phone is paired with the PC in Bluetooth settings, then try again."
                    audio.error == "needs-wifi" -> "Audio over this connection needs Wi-Fi. Put the phone and the PC on the same Wi-Fi network, then try again."
                    audio.error == "declined" -> "Audio wasn't shared because it wasn't confirmed on this phone. Try again and confirm when Android asks."
                    audio.error == "timeout" -> "Nobody allowed the audio in time. Try again, then confirm on this phone."
                    audio.error != null -> "This phone couldn't play its audio on your PC. Try again; if it keeps failing, restart Duet on the phone and the PC."
                    audio.state == "on" && audio.via == "bluetooth" -> "Playing on your PC over Bluetooth."
                    audio.state == "on" -> "Playing on your PC."
                    audio.state == "connecting" -> "Connecting audio…"
                    else -> "Hear this phone's sound, like music and videos, on your PC."
                },
                action = when (audio.state) {
                    "on" -> null
                    "connecting" -> HomeAction("Cancel") { request(false) }
                    else -> HomeAction("Play audio on PC", if (pc == null) CONNECT_FIRST else null) { request(true) }
                },
                settings = listOf(Setting("Silence this phone while your PC plays", "The phone's media volume goes to zero and comes back when the PC stops.", silenceWhilePlaying)),
                trouble = audio.error != null,
            ),
            needs = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                listOf(Need("Audio", "Lets your PC play this phone's sound.", listOf(Manifest.permission.RECORD_AUDIO), onFirstUse = true, wanted = waiting))
            } else {
                emptyList()
            },
        )
    }

    fun request(on: Boolean) {
        if (!on) current?.let { stream -> scope?.launch { stream.stop("Stop audio on the phone") } }
        host.post(AudioRequest(on))
    }

    fun onTileClick() {
        if (host.connectedPc.value != null) request(state.value.state == "idle")
    }

    fun showOn(tile: Tile) {
        val pc = host.connectedPc.value
        val audio = state.value.state
        tile.state = when {
            pc == null -> Tile.STATE_UNAVAILABLE
            audio == "idle" -> Tile.STATE_INACTIVE
            else -> Tile.STATE_ACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = when {
                pc == null -> "No PC"
                audio == "on" -> "Playing"
                audio == "connecting" -> "Connecting…"
                else -> pc.name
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
                            if (silenceWhilePlaying.state.value) silencePhone()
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
                NotificationCompat.Builder(context, REQUESTS_CHANNEL)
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
        const val REQUESTS_CHANNEL = "audio"
        const val REQUEST_ID = 1
        const val START_TIMEOUT_MILLIS = 60_000L
        const val SILENCED_FROM = "silencedFrom"
        const val TILE_SERVICE = "com.projectgraphite.duet.link.AudioTileService"
    }
}
