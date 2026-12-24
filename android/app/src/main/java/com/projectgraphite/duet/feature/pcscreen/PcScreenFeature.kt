package com.projectgraphite.duet.feature.pcscreen

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.media.AudioManager
import android.os.SystemClock
import android.util.Log
import android.view.Surface
import androidx.compose.ui.graphics.ImageBitmap
import androidx.core.content.edit
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_BITRATE
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_FPS
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_SIDE
import com.projectgraphite.duet.core.link.Conversation
import com.projectgraphite.duet.core.link.SessionStreamFeature
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.media.AndroidAudioFocus
import com.projectgraphite.duet.core.media.AudioPlayer
import com.projectgraphite.duet.core.media.AudioState
import com.projectgraphite.duet.core.media.AudioTrackSink
import com.projectgraphite.duet.core.media.AvcDecoders
import com.projectgraphite.duet.core.media.AvcLimits
import com.projectgraphite.duet.core.media.AvcPackets
import com.projectgraphite.duet.core.media.MediaCodecAacDecoder
import com.projectgraphite.duet.core.media.VideoDecoder
import com.projectgraphite.duet.core.media.pictureFrom
import com.projectgraphite.duet.core.media.screenQualitySettings
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.intOrNull
import java.io.IOException

internal data class PcScreenStatus(
    val advertisement: PcScreenState? = null,
    val requested: Boolean = false,
    val video: PcScreenOpen? = null,
    val showing: Boolean = false,
    val reconnecting: Boolean = false,
    val cursor: PcCursorShape? = null,
    val line: UiText? = null,
    val away: Boolean = false,
    val audioBlocked: Boolean = false,
    val audioLine: UiText? = null,
    val audioActive: Boolean = false,
    val displays: List<PcMonitor> = emptyList(),
) {
    val monitors get() = advertisement?.monitors.orEmpty()
    val elevated get() = advertisement?.elevated == true
    val together get() = advertisement?.multi == true
}

internal class PcScreenAuthorization(val peer: Conversation, val monitors: List<PcMonitor>, private val pairing: String) {
    val shown get() = monitors.map { it.id }

    fun samePc(other: PcScreenAuthorization) = peer.pcId == other.peer.pcId && pairing == other.pairing
}

internal class PcScreenFeature(
    private val host: FeatureHost,
    private val phoneAudio: StateFlow<AudioState> = MutableStateFlow(AudioState("idle")),
) : SessionStreamFeature {
    private val status = MutableStateFlow(PcScreenStatus())
    val state = status.asStateFlow()
    private val _pictures = MutableStateFlow(emptyMap<String, ImageBitmap>())
    val pictures = _pictures.asStateFlow()
    private val decoders by lazy { AvcDecoders() }
    val trackpad = host.preferences.flag("pcScreen.trackpad", true)
    val sound = host.preferences.flag("pcScreen.sound", true)
    val trackpadHint = host.preferences.flag("pcScreen.hint.trackpad", false)
    val touchHint = host.preferences.flag("pcScreen.hint.touch", false)
    val fullKeyboard = host.preferences.flag("pcScreen.keyboard.full", false)
    val typingPreview = host.preferences.flag("pcScreen.typing.preview", false)
    val typingCompose = host.preferences.flag("pcScreen.typing.compose", false)
    val pcName get() = host.connectedPc.value?.name
    val link get() = host.status
    private val hiddenDisplays = host.context.getSharedPreferences("pcScreen", Context.MODE_PRIVATE)
    private var scope: CoroutineScope? = null
    private var peer: Conversation? = null
    private var lastRequest = 0L
    private var stoppedLocally = 0L
    private var lastAudioRequest = 0L
    private var stoppedAudioLocally = 0L
    private var current: Viewing? = null
    private var audio: AudioViewing? = null
    private var recovery: Recovery? = null
    private var phoneAudioBlocked = false
    private var phoneAudioWatch: Job? = null
    private val decoderSlot = Mutex()
    private val audioSlot = Mutex()

    override val messageTypes = setOf("pcScreenState", "pcScreenPicture", "pcAudioState")
    override val streamTypes = setOf("pcScreen", "pcAudio")
    override val settings = screenQualitySettings(host.context, "pcScreen")
    override val quickActions = listOf(
        QuickAction("pcScreen", host.context.getString(R.string.pcscreen_show_pc_screen), activity = PcScreenActivity::class.java) {
            PendingIntent.getActivity(it, 0, Intent(it, PcScreenActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        },
    )

    override val home = combine(state, host.status, host.connectedPcApp) { view, link, pcApp ->
        val context = host.context
        val pc = view.advertisement
        val unavailable = when {
            pcTooOldForScreen(pcApp) -> pcScreenReason("too-old")
            pc == null -> link.unavailable ?: pcScreenReason("unavailable")
            !pc.enabled -> pcScreenReason("disabled")
            pc.monitors.isEmpty() -> pcScreenReason("unavailable")
            else -> null
        }
        FeatureHome(
            card = FeatureCard(
                context.getString(R.string.pcscreen_pc_screen),
                (view.line ?: when {
                    view.showing -> UiText(R.string.pcscreen_on)
                    view.reconnecting -> UiText(R.string.pcscreen_reconnecting)
                    view.requested -> UiText(R.string.pcscreen_connecting)
                    else -> unavailable ?: UiText(R.string.pcscreen_ready)
                }).resolve(context),
                if (view.showing) Tone.Live else if (view.requested) Tone.Waiting else Tone.Calm,
                listOf(HomeAction(context.getString(R.string.pcscreen_open_pc_screen), unavailable?.resolve(context)) { open() }),
                detail = link.limits?.let(context::getString),
            ),
        )
    }

    fun open(display: String? = null) {
        host.context.startActivity(Intent(host.context, PcScreenActivity::class.java).putExtra(PcScreenActivity.DISPLAY, display).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    @Synchronized
    override fun start(scope: CoroutineScope) {
        this.scope = scope
        phoneAudioBlocked = phoneAudio.value.state != "idle"
        status.value = status.value.copy(audioBlocked = phoneAudioBlocked)
        phoneAudioWatch = scope.launch {
            phoneAudio.collect { state -> onPhoneAudio(state.state != "idle") }
        }
    }

    @Synchronized
    override fun stop() {
        phoneAudioWatch?.cancel()
        phoneAudioWatch = null
        finish("connection-lost", notifyPc = false)
        peer = null
        status.value = PcScreenStatus()
        _pictures.value = emptyMap()
        scope = null
    }

    @Synchronized
    override fun sessionChanged(session: Conversation?, canResume: Boolean) {
        if (peer === session) return
        if (canResume) lost(notifyPc = false)
        else finish("connection-lost", notifyPc = false)
        peer = session
        if (recovery != null && session != null && session.pcId != recovery?.viewing?.authorization?.peer?.pcId)
            finish("connection-lost", notifyPc = false)
        status.value = status.value.copy(advertisement = null, away = session?.route == RouteKind.Away)
        _pictures.value = emptyMap()
    }

    @Synchronized
    override fun moved(route: RouteKind) {
        status.value = status.value.copy(away = route == RouteKind.Away)
        audio?.player?.follow(status.value.away)
    }

    @Synchronized
    override fun receive(session: Conversation, type: String, body: JsonObject) {
        if (peer !== session) return
        if (type == "pcAudioState") {
            receiveAudio(body.decode())
            return
        }
        if (type == "pcScreenPicture") {
            val picture = body.decode<PcScreenPicture>()
            if (status.value.advertisement?.pictures != true || status.value.monitors.none { it.id == picture.monitor }) return
            pictureFrom(picture.data)?.let { shown -> _pictures.update { it + (picture.monitor to shown) } }
            return
        }
        val wire = body.decode<PcScreenState>()
        if (wire.state !in setOf("idle", "connecting", "on")) return
        val previous = status.value
        val advertisement = wire.copy(monitors = if (wire.enabled) wire.monitors.filter { it.id.isNotEmpty() && it.width > 1 && it.height > 1 }.distinctBy { it.id } else emptyList())
        status.value = previous.copy(
            advertisement = advertisement,
            line = when {
                !advertisement.enabled -> pcScreenReason("disabled")
                wire.request == lastRequest && wire.request != stoppedLocally && wire.error != null -> pcScreenReason(wire.error)
                previous.advertisement?.enabled != true -> null
                else -> previous.line
            },
        )
        _pictures.update { taken -> if (advertisement.pictures) taken.filterKeys { id -> advertisement.monitors.any { it.id == id } } else emptyMap() }
        val request = current?.id ?: recovery?.viewing?.id
        when {
            !advertisement.enabled -> finish("disabled", notifyPc = false)
            wire.request == request && wire.request != null && wire.request != stoppedLocally && (wire.error != null || wire.state == "idle") -> {
                if (wire.error == "connection-lost") lost(notifyPc = false)
                else finish(wire.error ?: "stopped-on-pc", notifyPc = false)
            }
        }
    }

    suspend fun keepPicturesCurrent() {
        host.connectedRoute.collectLatest { route ->
            while (true) {
                host.post(PcScreenLook())
                delay(if (route == RouteKind.WiFi) PICTURE_MILLIS else SAVING_PICTURE_MILLIS)
            }
        }
    }

    @Synchronized
    fun authorize(wanted: List<String>?): PcScreenAuthorization? {
        val active = peer ?: return null
        val paired = host.connectedPc.value?.takeIf { it.id == active.pcId } ?: return null
        val advertised = status.value.advertisement?.takeIf { it.enabled } ?: return null
        val shown = pcShownMonitors(advertised.monitors, advertised.multi,
            wanted ?: pcDefaultMonitors(advertised.monitors, advertised.multi, hiddenDisplays.getStringSet(active.pcId, emptySet()).orEmpty()))
        return shown.takeIf { it.isNotEmpty() }?.let { PcScreenAuthorization(active, it, paired.tokenHash) }
    }

    @Synchronized
    fun hide(display: String, hidden: Boolean) {
        val pc = peer?.pcId ?: return
        val current = hiddenDisplays.getStringSet(pc, emptySet()).orEmpty()
        hiddenDisplays.edit { putStringSet(pc, if (hidden) current + display else current - display) }
    }

    fun limits(authorization: PcScreenAuthorization): AvcLimits? {
        val away = authorization.peer.route == RouteKind.Away
        val layout = pcLayout(authorization.monitors) ?: return null
        val values = host.settings.values.value
        val size = pcStreamSide(values["pcScreen.size"]?.intOrNull, layout, authorization.monitors, if (away) AWAY_MAX_VIDEO_SIDE else 3840)
        val fps = minOf(values["pcScreen.fps"]?.intOrNull ?: 120, if (away) AWAY_MAX_VIDEO_FPS else 120)
        return decoders.limits(layout.width, layout.height, size, fps)
    }

    @Synchronized
    fun begin(owner: Any, authorization: PcScreenAuthorization, surface: Surface, limits: AvcLimits, mode: PcInputMode): String? {
        val active = scope ?: return "connection-lost"
        if (peer !== authorization.peer) return "connection-lost"
        if (status.value.advertisement?.enabled != true) return "disabled"
        if (authorization.monitors.any { wanted -> status.value.monitors.none { it.id == wanted.id } }) return "monitor-lost"
        if (!surface.isValid || current != null) return "unavailable"
        val id = ++lastRequest
        if (!authorization.peer.enqueue(DuetJson.encodeToString(PcScreenStart(id, authorization.shown.first(), limits.size, limits.fps, authorization.shown)))) {
            return "connection-lost"
        }
        current = Viewing(id, owner, authorization, surface, limits, mode, active.launch {
            delay(START_TIMEOUT_MILLIS)
            synchronized(this@PcScreenFeature) {
                if (current?.id == id && !status.value.showing) finish("timeout", notifyPc = true)
            }
        })
        val previous = status.value
        status.value = previous.copy(requested = true, showing = false, cursor = null, displays = authorization.monitors, line = when {
            recovery != null -> UiText(R.string.pcscreen_reconnecting)
            previous.video == null -> UiText(R.string.pcscreen_connecting)
            previous.video.shown != authorization.shown -> UiText(R.string.pcscreen_switching_display)
            else -> UiText(R.string.pcscreen_updating_stream)
        })
        return null
    }

    @Synchronized
    fun stop(owner: Any) {
        if (current?.owner === owner || recovery?.viewing?.owner === owner) finish(null, notifyPc = true)
    }

    @Synchronized
    fun changeQuality(owner: Any, value: JsonPrimitive) =
        current?.owner === owner && status.value.showing && host.settings.change("pcScreen.quality", value)

    val qualityChoices get() = host.settings.declared("pcScreen.quality")?.choices.orEmpty()
    val settingValues get() = host.settings.values

    @Synchronized
    fun restart(owner: Any, authorization: PcScreenAuthorization, surface: Surface, limits: AvcLimits, mode: PcInputMode): String? {
        val previous = current ?: recovery?.viewing ?: return "connection-lost"
        if (previous.owner !== owner || !previous.authorization.samePc(authorization) ||
            peer !== authorization.peer || !surface.isValid) return "connection-lost"
        recovery?.job?.cancel()
        recovery = null
        detach(notifyPc = true)
        return begin(owner, authorization, surface, limits, mode)?.also { finish(it, notifyPc = false) }
    }

    @Synchronized
    fun mode(owner: Any, mode: PcInputMode) {
        recovery?.viewing?.takeIf { it.owner === owner }?.mode = mode
        val viewing = current?.takeIf { it.owner === owner } ?: return
        if (viewing.mode == mode) return
        viewing.mode = mode
        status.value = status.value.copy(cursor = null)
        if (viewing.outbox?.offer(DuetJson.encodeToString(PcCursorMode(mode == PcInputMode.Trackpad))) == false)
            lost(notifyPc = true)
    }

    inline fun <reified T> send(owner: Any, command: T) {
        sendLine(owner, DuetJson.encodeToString(command))
    }

    @Synchronized
    fun sendLine(owner: Any, line: String) {
        val viewing = current?.takeIf { it.owner === owner } ?: return
        val outbox = viewing.outbox ?: return
        if (status.value.showing && !outbox.offer(line)) lost(notifyPc = true)
    }

    @Synchronized
    fun sas(owner: Any) {
        if (status.value.elevated) send(owner, PcSas())
    }

    @Synchronized
    fun gesture(owner: Any, action: String?, button: String, x: Float, y: Float, dx: Float = 0f, dy: Float = 0f) {
        val viewing = current ?: return
        if (viewing.owner !== owner || !status.value.showing) return
        if (viewing.outbox?.offer(action, button, x, y, dx, dy) == false) lost(notifyPc = true)
    }

    @Synchronized
    fun setSound(owner: Any, on: Boolean) {
        sound.set(on)
        if (current?.owner !== owner) return
        if (on) {
            status.value = status.value.copy(audioLine = null)
            maybeStartAudio()
        } else {
            detachAudio(notifyPc = true, line = null)
        }
    }

    @Synchronized
    override fun pipeWanted(session: Conversation, type: String) = when (type) {
        "pcScreen" -> peer === session && current?.stream == null && current != null
        "pcAudio" -> pcAudioPipeWanted(
            sameSession = peer === session,
            viewingLive = current?.let { it.authorization.peer === session && it.stream != null } == true,
            audioPending = audio?.let { it.viewing === current && it.stream == null } == true,
            phoneAudioBlocked = phoneAudioBlocked,
        )
        else -> false
    }

    override fun stream(session: Conversation, type: String, body: JsonObject): suspend (Stream) -> Unit {
        if (type == "pcAudio") {
            val request = body.decode<PcAudioOpen>()
            return { serveAudio(session, it, request) }
        }
        val request = body.decode<PcScreenOpen>()
        return { serve(session, it, request) }
    }

    private suspend fun serve(session: Conversation, stream: Stream, request: PcScreenOpen): Unit = decoderSlot.withLock {
        if (session.route == RouteKind.Away && request.bitrate > AWAY_MAX_VIDEO_BITRATE) return@withLock stream.reject("unavailable")
        val viewing = synchronized(this) {
            current?.takeIf {
                peer === session && it.authorization.peer === session && it.id == request.request &&
                    it.authorization.shown == request.shown && it.stream == null && it.surface.isValid &&
                    maxOf(request.width, request.height) <= it.limits.size && request.fps <= it.limits.fps
            }
        } ?: return@withLock stream.reject("unavailable")
        val name = decoders.nameFor(request.width, request.height, request.fps) ?: return@withLock stream.reject("unavailable")
        val outbox = PcScreenOutbox()
        val admitted = synchronized(this) {
            (current === viewing && viewing.stream == null && viewing.surface.isValid).also {
                if (it) {
                    viewing.stream = stream
                    viewing.outbox = outbox
                    outbox.offer(DuetJson.encodeToString(PcCursorMode(viewing.mode == PcInputMode.Trackpad)))
                }
            }
        }
        if (!admitted) {
            return@withLock stream.reject("unavailable")
        }
        var reason: String? = "connection-lost"
        try {
            stream.ready(PcScreenReady())
            coroutineScope {
                val writer = launch {
                    try {
                        val entry = PcScreenOutbox.Entry()
                        while (true) {
                            if (outbox.take(entry)) stream.sendLine(entry.encode())
                            else outbox.awaitInput()
                        }
                    } catch (failed: IOException) {
                        stream.close("PC screen input write failed")
                        throw failed
                    }
                }
                try {
                    VideoDecoder(name, request.width, request.height, viewing.surface) {
                        synchronized(this@PcScreenFeature) {
                            if (current === viewing && !status.value.showing) {
                                viewing.timeout.cancel()
                                recovery?.job?.cancel()
                                recovery = null
                                status.value = status.value.copy(showing = true, reconnecting = false, video = request, line = null)
                                Log.i(LOG_TAG, "PC screen: first frame decoded")
                                maybeStartAudio()
                            }
                        }
                    }.use { decoder ->
                        val packets = AvcPackets(decoder) { outbox.offer(DuetJson.encodeToString(PcScreenKeyframe())) }
                        while (true) {
                            val packet = stream.readPacket() ?: break
                            if (packet.flags and Stream.END_OF_STREAM != 0) {
                                reason = packet.payload.decodeToString(endIndex = minOf(packet.payload.size, 256)).ifEmpty { null }
                                break
                            }
                            if (packet.flags == Stream.CURSOR_SHAPE) {
                                val shape = PcCursorShape.parse(packet.payload) ?: continue
                                synchronized(this@PcScreenFeature) {
                                    if (current === viewing) status.value = status.value.copy(cursor = shape)
                                }
                                continue
                            }
                            try {
                                packets.accept(packet)
                            } catch (failed: IOException) {
                                reason = "unavailable"
                                throw failed
                            }
                        }
                    }
                } finally {
                    writer.cancel()
                    stream.close("PC screen ended")
                }
            }
        } catch (cancelled: CancellationException) {
            throw cancelled
        } catch (failed: IllegalStateException) {
            reason = "unavailable"
            throw IOException("PC screen decoder failed", failed)
        } catch (failed: IllegalArgumentException) {
            reason = "unavailable"
            throw IOException("PC screen decoder rejected the format", failed)
        } finally {
            synchronized(this) {
                if (current === viewing) {
                    if (reason == "connection-lost") lost(notifyPc = true)
                    else finish(reason, notifyPc = false)
                }
            }
        }
    }

    private fun finish(reason: String?, notifyPc: Boolean) {
        if (current == null && recovery == null && !status.value.requested) return
        recovery?.job?.cancel()
        recovery = null
        detach(notifyPc)
        status.value = status.value.copy(requested = false, video = null, showing = false, reconnecting = false,
            cursor = null, line = reason?.let(::pcScreenReason), audioLine = null, displays = emptyList())
    }

    private fun lost(notifyPc: Boolean) {
        val viewing = current ?: return
        val active = scope
        if (active == null || (viewing.stream == null && recovery == null)) {
            finish("connection-lost", notifyPc)
            return
        }
        detach(notifyPc)
        status.value = status.value.copy(showing = false, requested = true, reconnecting = true, cursor = null, line = UiText(R.string.pcscreen_reconnecting))
        if (recovery != null) return
        val retry = PcScreenRetry(SystemClock::elapsedRealtime)
        recovery = Recovery(viewing, active.launch {
            while (true) {
                delay(retry.remaining())
                synchronized(this@PcScreenFeature) {
                    if (recovery?.viewing !== viewing) return@launch
                    if (retry.expired()) {
                        finish("timeout", notifyPc = true)
                        return@launch
                    }
                    val authorization = if (retry.attemptDue(current != null)) authorize(viewing.authorization.shown) else null
                    if (authorization != null) {
                        if (!viewing.authorization.samePc(authorization)) {
                            finish("connection-lost", notifyPc = false)
                            return@launch
                        }
                        val limits = limits(authorization)
                        if (limits == null) {
                            finish("unavailable", notifyPc = false)
                            return@launch
                        }
                        begin(viewing.owner, authorization, viewing.surface, limits, viewing.mode)
                    }
                    retry.attempted()
                }
            }
        })
    }

    private fun detach(notifyPc: Boolean) {
        detachAudio(notifyPc, line = null)
        val viewing = current ?: return
        current = null
        viewing.timeout.cancel()
        viewing.authorization.peer.session?.cancelPipes("pcScreen")
        if (notifyPc) {
            stoppedLocally = viewing.id
            viewing.authorization.peer.enqueue(DuetJson.encodeToString(PcScreenStop(viewing.id)))
        }
        viewing.stream?.let { stream -> scope?.launch { stream.close("PC screen stopped on the phone") } }
    }

    @Synchronized
    private fun onPhoneAudio(blocked: Boolean) {
        if (phoneAudioBlocked == blocked) return
        phoneAudioBlocked = blocked
        if (blocked) {
            detachAudio(notifyPc = true, line = null)
            status.value = status.value.copy(audioBlocked = true, audioLine = null)
        } else {
            status.value = status.value.copy(audioBlocked = false)
            maybeStartAudio()
        }
    }

    private fun receiveAudio(wire: PcAudioState) {
        val reason = pcAudioStateStopReason(wire, audio?.id, stoppedAudioLocally) ?: return
        detachAudio(notifyPc = false, line = if (reason == "stopped-on-pc") null else pcAudioReason(reason))
    }

    private fun maybeStartAudio() {
        val active = scope ?: return
        val viewing = current ?: return
        if (!canStartPcAudio(
                sameSession = peer === viewing.authorization.peer,
                showing = status.value.showing,
                enabled = status.value.advertisement?.enabled == true,
                soundWanted = sound.state.value,
                phoneAudioBlocked = phoneAudioBlocked,
                hasAudio = audio != null,
            )
        ) return
        val id = ++lastAudioRequest
        if (!viewing.authorization.peer.enqueue(DuetJson.encodeToString(PcAudioRequest(id, true)))) return
        audio = AudioViewing(id, viewing, active.launch {
            delay(START_TIMEOUT_MILLIS)
            synchronized(this@PcScreenFeature) {
                if (audio?.id == id && audio?.stream == null) {
                    detachAudio(notifyPc = true, line = pcAudioReason("timeout"))
                }
            }
        })
        status.value = status.value.copy(audioLine = null, audioActive = true)
    }

    private suspend fun serveAudio(session: Conversation, stream: Stream, request: PcAudioOpen): Unit = audioSlot.withLock {
        val (refusal, target) = synchronized(this) {
            val error = pcAudioStreamRefusal(
                route = session.route,
                codec = request.codec,
                bitrate = request.bitrate,
                sameSession = peer === session,
                viewingLive = current?.let { it.authorization.peer === session && it.stream != null } == true,
                audioMatches = audio?.let { it.viewing === current && it.id == request.request && it.stream == null } == true,
                phoneAudioBlocked = phoneAudioBlocked,
            )
            if (error != null) return@synchronized error to null
            val pending = audio!!
            pending.stream = stream
            pending.timeout.cancel()
            null to pending
        }
        if (refusal != null || target == null) return@withLock stream.reject(refusal ?: "unavailable")
        var reason: String? = "connection-lost"
        var accepted = false
        try {
            val player = AudioPlayer(
                codec = request.codec,
                sampleRate = request.sampleRate,
                channels = request.channels,
                away = session.route == RouteKind.Away,
                sink = AudioTrackSink(request.sampleRate),
                aac = if (request.codec == "aac") MediaCodecAacDecoder(request.sampleRate, request.channels, request.bitrate) else null,
                focus = AndroidAudioFocus(host.context.getSystemService(AudioManager::class.java)),
                onStop = {
                    scope?.launch {
                        synchronized(this@PcScreenFeature) {
                            if (audio === target) detachAudio(notifyPc = true, line = null)
                        }
                    }
                },
            )
            val attached = synchronized(this) {
                (audio === target && current === target.viewing).also {
                    if (it) target.player = player
                }
            }
            if (!attached) {
                player.close()
                return@withLock stream.reject("unavailable")
            }
            player.use { active ->
                accepted = true
                stream.ready(PcScreenReady())
                active.start()
                Log.i(LOG_TAG, "PC audio started (${request.codec}, ${request.sampleRate} Hz, ${request.channels} ch)")
                val noisy = object : BroadcastReceiver() {
                    override fun onReceive(context: Context, intent: Intent) {
                        synchronized(this@PcScreenFeature) {
                            if (audio === target) detachAudio(notifyPc = true, line = PC_AUDIO_NOISY_NOTE)
                        }
                    }
                }
                host.context.registerReceiver(noisy, IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY))
                try {
                    while (true) {
                        val packet = stream.readPacket() ?: break
                        if (packet.flags and Stream.END_OF_STREAM != 0) {
                            reason = packet.payload.decodeToString(endIndex = minOf(packet.payload.size, 256)).ifEmpty { null }
                            break
                        }
                        try {
                            active.accept(packet)
                        } catch (failed: IOException) {
                            reason = "unavailable"
                            throw failed
                        }
                    }
                } finally {
                    host.context.unregisterReceiver(noisy)
                }
            }
        } catch (cancelled: CancellationException) {
            throw cancelled
        } catch (failed: IOException) {
            if (!accepted) {
                reason = "unavailable"
                stream.reject("unavailable")
            }
            throw failed
        } catch (failed: IllegalStateException) {
            reason = "unavailable"
            if (!accepted) stream.reject("unavailable")
            throw IOException("PC audio player failed", failed)
        } catch (failed: IllegalArgumentException) {
            reason = "unavailable"
            if (!accepted) stream.reject("unavailable")
            throw IOException("PC audio player rejected the format", failed)
        } finally {
            stream.close("PC audio ended")
            synchronized(this) {
                if (audio === target) {
                    detachAudio(
                        notifyPc = reason == "connection-lost",
                        line = reason?.takeIf { it != "stopped-on-pc" && it != "connection-lost" }?.let(::pcAudioReason),
                    )
                }
            }
        }
    }

    private fun detachAudio(notifyPc: Boolean, line: UiText?) {
        val active = audio
        audio = null
        status.value = status.value.copy(audioLine = line, audioActive = false)
        if (active == null) return
        active.timeout.cancel()
        active.viewing.authorization.peer.session?.cancelPipes("pcAudio")
        if (notifyPc) {
            stoppedAudioLocally = active.id
            active.viewing.authorization.peer.enqueue(DuetJson.encodeToString(PcAudioRequest(active.id, false)))
        }
        val player = active.player
        val stream = active.stream
        val runner = scope
        if (runner != null) {
            runner.launch {
                player?.close()
                stream?.close("PC audio stopped on the phone")
            }
        } else {
            player?.close()
            stream?.close("PC audio stopped on the phone")
        }
    }

    private class AudioViewing(
        val id: Long,
        val viewing: Viewing,
        val timeout: Job,
        var stream: Stream? = null,
        var player: AudioPlayer? = null,
    )

    private class Recovery(val viewing: Viewing, val job: Job)

    private class Viewing(
        val id: Long,
        val owner: Any,
        val authorization: PcScreenAuthorization,
        val surface: Surface,
        val limits: AvcLimits,
        var mode: PcInputMode,
        val timeout: Job,
        var stream: Stream? = null,
        var outbox: PcScreenOutbox? = null,
    )

    private companion object {
        const val START_TIMEOUT_MILLIS = 20_000L
        const val PICTURE_MILLIS = 4_000L
        const val SAVING_PICTURE_MILLIS = 60_000L
    }
}
