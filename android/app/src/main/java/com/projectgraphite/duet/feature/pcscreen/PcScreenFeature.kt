package com.projectgraphite.duet.feature.pcscreen

import android.content.Intent
import android.os.SystemClock
import android.util.Log
import android.view.Surface
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickState
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_BITRATE
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_FPS
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_SIDE
import com.projectgraphite.duet.core.link.Session
import com.projectgraphite.duet.core.link.SessionStreamFeature
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.media.AvcDecoders
import com.projectgraphite.duet.core.media.AvcLimits
import com.projectgraphite.duet.core.media.AvcPackets
import com.projectgraphite.duet.core.media.VideoDecoder
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.feature.screen.screenQualitySettings
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.io.IOException

internal data class PcScreenStatus(
    val advertisement: PcScreenState? = null,
    val requested: Boolean = false,
    val video: PcScreenOpen? = null,
    val showing: Boolean = false,
    val reconnecting: Boolean = false,
    val cursor: PcCursorShape? = null,
    val line: String? = null,
    val away: Boolean = false,
) {
    val monitors get() = advertisement?.monitors.orEmpty()
}

internal class PcScreenAuthorization(val peer: Session, val monitor: PcMonitor, private val pairing: String) {
    fun samePc(other: PcScreenAuthorization) = peer.pcId == other.peer.pcId && pairing == other.pairing
}

internal class PcScreenFeature(private val host: FeatureHost) : SessionStreamFeature {
    private val status = MutableStateFlow(PcScreenStatus())
    val state = status.asStateFlow()
    private val decoders by lazy { AvcDecoders() }
    val trackpad = host.preferences.flag("pcScreen.trackpad", true)
    private var scope: CoroutineScope? = null
    private var peer: Session? = null
    private var lastRequest = 0L
    private var stoppedLocally = 0L
    private var current: Viewing? = null
    private var recovery: Recovery? = null
    private val decoderSlot = Mutex()

    override val messageTypes = setOf("pcScreenState")
    override val streamTypes = setOf("pcScreen")
    override val module = Module("pcScreen", "PC screen", DuetIcons.monitor)
    override val settings = screenQualitySettings("pcScreen")

    override val home = state.map { view ->
        val pc = view.advertisement ?: return@map FeatureHome()
        val unavailable = when {
            !pc.enabled -> pcScreenReason("disabled")
            pc.monitors.isEmpty() -> pcScreenReason("unavailable")
            else -> null
        }
        FeatureHome(
            card = FeatureCard(
                "PC screen",
                view.line ?: when {
                    view.showing -> "On"
                    view.reconnecting -> "Reconnecting…"
                    view.requested -> "Connecting…"
                    !pc.enabled -> pcScreenReason("disabled")
                    pc.monitors.isEmpty() -> pcScreenReason("unavailable")
                    else -> "Ready"
                },
                if (view.showing) Tone.Live else if (view.requested) Tone.Waiting else Tone.Calm,
                listOf(HomeAction("Open PC screen", unavailable, run = ::open)),
                detail = PC_SCREEN_AWAY_NOTE.takeIf { view.away },
            ),
            quick = listOf(Quick("PC screen", DuetIcons.monitor, when {
                view.showing -> QuickState.On
                view.requested -> QuickState.Busy
                else -> QuickState.Off
            }, unavailable, ::open)),
        )
    }

    private fun open() {
        host.context.startActivity(Intent(host.context, PcScreenActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    @Synchronized
    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    @Synchronized
    override fun stop() {
        finish("connection-lost", notifyPc = false)
        peer = null
        status.value = PcScreenStatus()
        scope = null
    }

    @Synchronized
    override fun sessionChanged(session: Session?, canResume: Boolean) {
        if (peer === session) return
        if (canResume) lost(notifyPc = false)
        else finish("connection-lost", notifyPc = false)
        peer = session
        if (recovery != null && session != null && session.pcId != recovery?.viewing?.authorization?.peer?.pcId)
            finish("connection-lost", notifyPc = false)
        status.value = status.value.copy(advertisement = null, away = session?.route == RouteKind.Away)
    }

    @Synchronized
    override fun receive(session: Session, type: String, body: JsonObject) {
        if (peer !== session) return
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
        val request = current?.id ?: recovery?.viewing?.id
        when {
            !advertisement.enabled -> finish("disabled", notifyPc = false)
            wire.request == request && wire.request != null && wire.request != stoppedLocally && (wire.error != null || wire.state == "idle") -> {
                if (wire.error == "connection-lost") lost(notifyPc = false)
                else finish(wire.error ?: "stopped-on-pc", notifyPc = false)
            }
        }
    }

    @Synchronized
    fun authorize(monitor: String?): PcScreenAuthorization? {
        val active = peer ?: return null
        val paired = host.connectedPc.value?.takeIf { it.id == active.pcId } ?: return null
        val available = status.value.advertisement?.takeIf { it.enabled }?.monitors.orEmpty()
        val selected = if (monitor == null) available.firstOrNull { it.primary } ?: available.firstOrNull()
        else available.firstOrNull { it.id == monitor }
        return selected?.let { PcScreenAuthorization(active, it, paired.tokenHash) }
    }

    fun limits(monitor: PcMonitor) = decoders.limits(monitor.width, monitor.height)

    @Synchronized
    fun begin(owner: Any, authorization: PcScreenAuthorization, surface: Surface, limits: AvcLimits, mode: PcInputMode): String? {
        val active = scope ?: return "connection-lost"
        if (peer !== authorization.peer) return "connection-lost"
        if (status.value.advertisement?.enabled != true) return "disabled"
        if (status.value.monitors.none { it.id == authorization.monitor.id }) return "monitor-lost"
        if (!surface.isValid || current != null) return "unavailable"
        val id = ++lastRequest
        val permitted = if (authorization.peer.route == RouteKind.Away) {
            AvcLimits(limits.size.coerceAtMost(AWAY_MAX_VIDEO_SIDE), limits.fps.coerceAtMost(AWAY_MAX_VIDEO_FPS))
        } else limits
        if (!authorization.peer.enqueue(DuetJson.encodeToString(PcScreenStart(id, authorization.monitor.id, permitted.size, permitted.fps)))) {
            return "connection-lost"
        }
        current = Viewing(id, owner, authorization, surface, permitted, mode, active.launch {
            delay(START_TIMEOUT_MILLIS)
            synchronized(this@PcScreenFeature) {
                if (current?.id == id && !status.value.showing) finish("timeout", notifyPc = true)
            }
        })
        status.value = status.value.copy(requested = true, line = if (recovery != null) "Reconnecting…" else "Connecting…")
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
        val previous = current ?: recovery?.viewing ?: return null
        if (previous.owner !== owner || !previous.authorization.samePc(authorization) ||
            peer !== authorization.peer || !surface.isValid) return "connection-lost"
        finish(null, notifyPc = true)
        return begin(owner, authorization, surface, limits, mode)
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
    fun gesture(owner: Any, action: String?, button: String, x: Float, y: Float, dx: Float = 0f, dy: Float = 0f) {
        val viewing = current ?: return
        if (viewing.owner !== owner || !status.value.showing) return
        if (viewing.outbox?.offer(action, button, x, y, dx, dy) == false) lost(notifyPc = true)
    }

    @Synchronized
    override fun pipeWanted(session: Session, type: String) = peer === session && current?.stream == null && current != null

    override fun stream(session: Session, type: String, body: JsonObject): suspend (Stream) -> Unit {
        val request = body.decode<PcScreenOpen>()
        return { serve(session, it, request) }
    }

    private suspend fun serve(session: Session, stream: Stream, request: PcScreenOpen): Unit = decoderSlot.withLock {
        if (session.route == RouteKind.Away && request.bitrate > AWAY_MAX_VIDEO_BITRATE) return@withLock stream.reject("unavailable")
        val viewing = synchronized(this) {
            current?.takeIf {
                peer === session && it.authorization.peer === session && it.id == request.request &&
                    it.authorization.monitor.id == request.monitor && it.stream == null && it.surface.isValid &&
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
        if (current == null && recovery == null) return
        recovery?.job?.cancel()
        recovery = null
        detach(notifyPc)
        status.value = status.value.copy(requested = false, video = null, showing = false, reconnecting = false,
            cursor = null, line = reason?.let(::pcScreenReason))
    }

    private fun lost(notifyPc: Boolean) {
        val viewing = current ?: return
        val active = scope
        if (active == null || (viewing.stream == null && recovery == null)) {
            finish("connection-lost", notifyPc)
            return
        }
        detach(notifyPc)
        status.value = status.value.copy(showing = false, requested = true, reconnecting = true, cursor = null, line = "Reconnecting…")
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
                    val authorization = if (current?.stream == null) authorize(viewing.authorization.monitor.id) else null
                    if (authorization != null) {
                        if (!viewing.authorization.samePc(authorization)) {
                            finish("connection-lost", notifyPc = false)
                            return@launch
                        }
                        detach(notifyPc = true)
                        begin(viewing.owner, authorization, viewing.surface, viewing.limits, viewing.mode)
                    }
                    retry.attempted()
                }
            }
        })
    }

    private fun detach(notifyPc: Boolean) {
        val viewing = current ?: return
        current = null
        viewing.timeout.cancel()
        viewing.authorization.peer.cancelPipes("pcScreen")
        if (notifyPc) {
            stoppedLocally = viewing.id
            viewing.authorization.peer.enqueue(DuetJson.encodeToString(PcScreenStop(viewing.id)))
        }
        viewing.stream?.let { stream -> scope?.launch { stream.close("PC screen stopped on the phone") } }
    }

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
    }
}
