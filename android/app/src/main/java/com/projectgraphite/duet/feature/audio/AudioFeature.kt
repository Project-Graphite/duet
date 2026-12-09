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
import com.projectgraphite.duet.core.NotificationControls
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.SharedSetting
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
import com.projectgraphite.duet.core.Shortcut
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.ui.FEATURE
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.cancelChildren
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.intOrNull
import java.util.concurrent.atomic.AtomicBoolean

internal const val AUDIO_OVER = "audio.over"
internal const val AUDIO_OVER_SCRCPY = "scrcpy"
internal const val SILENCE_PHONE_AUDIO = "audio.silencePhone"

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
    override val actions = setOf(STOP_AUDIO, START_AUDIO, LOWER_PLAYBACK_VOLUME, RAISE_PLAYBACK_VOLUME)
    override val module = Module("audio", context.getString(R.string.audio_title))
    override val quickActions = listOf(QuickAction("audio", context.getString(R.string.audio_play), STOP_AUDIO) { ActionReceiver.intent(it, START_AUDIO) })
    override val shortcuts = listOf(Shortcut("audio", context.getString(R.string.audio_play), START_AUDIO))

    private val notificationControls = NotificationControls(FEATURE + module.id, listOf(context.getString(R.string.audio_volume_down) to LOWER_PLAYBACK_VOLUME, context.getString(R.string.audio_volume_up) to RAISE_PLAYBACK_VOLUME))

    override val ongoing: Flow<Ongoing?> = combine(
        state,
        host.settings.advertised.map { PLAYBACK_VOLUME in it }.distinctUntilChanged(),
        host.settings.values.map { it[PLAYBACK_VOLUME]?.intOrNull }.distinctUntilChanged(),
    ) { audio, supported, volume ->
        if (audio.state != "on") return@combine null
        val controls = notificationControls.takeIf { audio.hasWifiPlayback && supported && volume != null }
        Ongoing({ pcName ->
            when {
                controls != null -> context.getString(R.string.audio_ongoing_volume, pcName, volume)
                audio.via == "bluetooth" -> context.getString(R.string.audio_ongoing_bluetooth, pcName)
                else -> context.getString(R.string.audio_ongoing, pcName)
            }
        }, context.getString(R.string.audio_stop), STOP_AUDIO, controls)
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        host.preferences.takeLegacy("silenceWhilePlaying")?.let { host.settings.change(SILENCE_PHONE_AUDIO, JsonPrimitive(it)) }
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

    override fun disconnected() {
        _state.value = AudioState("idle")
    }

    override fun receive(type: String, body: JsonObject) {
        _state.value = body.decode()
    }

    override fun perform(intent: Intent) {
        when (intent.action) {
            START_AUDIO -> request(true)
            STOP_AUDIO -> request(false)
            LOWER_PLAYBACK_VOLUME -> adjustPlaybackVolume(-10)
            RAISE_PLAYBACK_VOLUME -> adjustPlaybackVolume(10)
        }
    }

    private fun adjustPlaybackVolume(step: Int) {
        val playing = state.value
        if (playing.state != "on" || !playing.hasWifiPlayback || PLAYBACK_VOLUME !in host.settings.advertised.value) return
        val volume = host.settings.values.value[PLAYBACK_VOLUME]?.intOrNull ?: return
        val next = (volume + step).coerceIn(0, 100)
        if (next != volume) host.settings.change(PLAYBACK_VOLUME, JsonPrimitive(next))
    }

    override fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit {
        val aac = (body["codecs"] as? JsonArray)?.any { (it as? JsonPrimitive)?.contentOrNull == "aac" } == true
        return { serve(it, aac) }
    }

    override val settings = listOf(
        pick(
            AUDIO_OVER, context.getString(R.string.audio_over), choice("auto", context.getString(R.string.audio_over_auto)),
            choice("auto", context.getString(R.string.audio_over_auto)), choice("bluetooth", context.getString(R.string.audio_over_bluetooth)),
            choice("wifi", context.getString(R.string.audio_over_wifi)), choice(AUDIO_OVER_SCRCPY, context.getString(R.string.audio_over_scrcpy)),
        ),
        SharedSetting(PLAYBACK_VOLUME, context.getString(R.string.audio_playback_volume), Owner.Pc, JsonPrimitive(100), range = 0..100),
        toggle(SILENCE_PHONE_AUDIO, context.getString(R.string.audio_silence_phone), Owner.Phone, true),
    )

    override val home: Flow<FeatureHome> = combine(state, waitingForPermission, host.status) { audio, waiting, link ->
        FeatureHome(
            card = when {
                audio.state == "on" -> FeatureCard(
                    context.getString(R.string.audio_title),
                    context.getString(if (audio.via == "bluetooth") R.string.audio_playing_bluetooth else R.string.audio_playing),
                    Tone.Live,
                    listOf(HomeAction(context.getString(R.string.audio_stop), done = context.getString(R.string.audio_stopped)) { request(false) }),
                )
                audio.state == "connecting" -> FeatureCard(context.getString(R.string.audio_title), context.getString(R.string.audio_connecting), Tone.Waiting, listOf(HomeAction(context.getString(R.string.audio_cancel)) { request(false) }))
                else -> FeatureCard(
                    context.getString(R.string.audio_title),
                    context.getString(
                        when {
                            audio.error != null -> R.string.audio_didnt_start
                            link.state != LinkState.Connected -> R.string.audio_not_connected
                            else -> R.string.audio_ready
                        },
                    ),
                    if (audio.error != null) Tone.Trouble else Tone.Calm,
                    listOf(HomeAction(context.getString(R.string.audio_play), link.unavailable?.resolve(context), context.getString(R.string.audio_starting)) { request(true) }),
                    when (audio.error) {
                        null -> null
                        "bluetooth-unavailable" -> context.getString(R.string.audio_error_bluetooth_unavailable)
                        "needs-wifi" -> context.getString(R.string.audio_error_needs_wifi)
                        "needs-extras" -> context.getString(R.string.audio_error_needs_extras)
                        "network-not-allowed" -> context.getString(R.string.audio_error_network_not_allowed)
                        "not-authorised" -> context.getString(R.string.audio_error_not_authorised)
                        "busy" -> context.getString(R.string.audio_error_busy)
                        "declined" -> context.getString(R.string.audio_error_declined)
                        "timeout" -> context.getString(R.string.audio_error_timeout)
                        else -> context.getString(R.string.audio_error_failed)
                    },
                )
            },
            quick = listOf(
                Quick(
                    context.getString(R.string.audio_play), DuetIcons.speaker,
                    when (audio.state) {
                        "on" -> QuickState.On
                        "connecting" -> QuickState.Busy
                        else -> QuickState.Off
                    },
                    if (audio.state != "on") link.unavailable?.resolve(context) else null,
                ) { request(audio.state != "on" && audio.state != "connecting") },
            ),
            needs = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                listOf(Need(context.getString(R.string.audio_need_title), context.getString(R.string.audio_need_why), listOf(Manifest.permission.RECORD_AUDIO), onFirstUse = true, wanted = waiting))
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
        if (host.status.value.state == LinkState.Connected) request(state.value.state == "idle")
    }

    fun showOn(tile: Tile) {
        val link = host.status.value
        val connected = link.state == LinkState.Connected
        val audio = state.value.state
        tile.state = when {
            !connected -> Tile.STATE_UNAVAILABLE
            audio == "idle" -> Tile.STATE_INACTIVE
            else -> Tile.STATE_ACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = when {
                !connected -> link.label.resolve(context)
                audio == "on" -> context.getString(R.string.audio_playing)
                audio == "connecting" -> context.getString(R.string.audio_connecting)
                else -> context.getString(R.string.audio_ready)
            }
        }
        tile.updateTile()
    }

    private suspend fun serve(stream: Stream, aac: Boolean) {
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
                        projection = host.capture.acquire(this@AudioFeature, context.getString(R.string.audio_allow_playback), stream::pending) {
                            scope?.launch { stream.end("capture-lost", "Android stopped the audio capture") }
                        }
                        projection != null
                    }
                    when (granted) {
                        null -> stream.reject("timeout")
                        false -> stream.reject("declined")
                        true -> {
                            restoreVolume(lastChance = true)
                            if (host.settings.isOn(SILENCE_PHONE_AUDIO)) silencePhone()
                            try {
                                AudioSession(stream, projection!!, aac).also { session = it }.run()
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
                    .setContentTitle(context.getString(R.string.audio_allow_title))
                    .setContentText(context.getString(R.string.audio_allow_text))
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
        const val LOWER_PLAYBACK_VOLUME = "com.projectgraphite.duet.LOWER_PLAYBACK_VOLUME"
        const val RAISE_PLAYBACK_VOLUME = "com.projectgraphite.duet.RAISE_PLAYBACK_VOLUME"
        const val PLAYBACK_VOLUME = "audio.playbackVolume"
        const val REQUEST_ID = 1
        const val START_TIMEOUT_MILLIS = 60_000L
        const val SILENCED_FROM = "silencedFrom"
        const val TILE_SERVICE = "com.projectgraphite.duet.link.AudioTileService"
    }
}
