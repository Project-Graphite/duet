package com.projectgraphite.duet.feature.streaming

import android.content.ComponentName
import android.content.Intent
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeSlot
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.link.AudioTileService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

data class StreamStatus(val mode: String = "idle", val error: String? = null, val via: String? = null)

class StreamingFeature(private val host: FeatureHost) : Feature {
    private val context = host.context

    private val _stream = MutableStateFlow(StreamStatus())
    val stream: StateFlow<StreamStatus> = _stream.asStateFlow()

    override val messageTypes = setOf("streamState")
    override val actions = setOf(STOP_STREAM)

    override val ongoing: Flow<Ongoing?> = stream.map { status ->
        if (status.mode == "idle") null
        else Ongoing(
            { pcName ->
                when {
                    status.mode == "audio" && status.via == "bluetooth" -> "Playing audio on $pcName over Bluetooth"
                    status.mode == "audio" -> "Playing audio on $pcName"
                    status.mode == "screen" -> "Mirroring screen to $pcName"
                    status.mode == "connecting" -> "Connecting to $pcName…"
                    else -> null
                }
            },
            "Stop streaming",
            STOP_STREAM,
        )
    }

    override fun start(scope: CoroutineScope) {
        scope.launch {
            combine(stream, host.connectedOverBluetooth) { status, overBluetooth -> status.mode != "idle" && status.via != "bluetooth" && !overBluetooth }
                .collect { host.holdWifi(this@StreamingFeature, it) }
        }
        scope.launch {
            combine(host.connectedPc, stream) { _, _ -> }
                .collect { TileService.requestListeningState(context, ComponentName(context, AudioTileService::class.java)) }
        }
    }

    override fun stop() {
        host.holdWifi(this, false)
        _stream.value = StreamStatus()
    }

    override fun disconnected() {
        _stream.value = StreamStatus()
    }

    override fun receive(type: String, body: JsonObject) {
        body.decode<StreamState>().let { _stream.value = StreamStatus(it.mode, it.error, it.via) }
    }

    override fun perform(intent: Intent) {
        requestStream("stop")
    }

    @Composable
    override fun cardStatus(connected: Boolean): String? = streamDescription(stream.collectAsState().value, connected)

    override fun homeRows(slot: HomeSlot, connected: Boolean, resumeCount: Int): List<@Composable () -> Unit> =
        if (slot == HomeSlot.Card) listOf { StreamButtons(this, connected) } else emptyList()

    fun requestStream(mode: String): Boolean = host.post(StreamRequest(mode))

    fun onTileClick() {
        if (host.connectedPc.value == null) return
        requestStream(if (stream.value.mode == "idle") "audio" else "stop")
    }

    fun showOn(tile: Tile) {
        val pc = host.connectedPc.value
        val mode = stream.value.mode
        tile.state = when {
            pc == null -> Tile.STATE_UNAVAILABLE
            mode == "idle" -> Tile.STATE_INACTIVE
            else -> Tile.STATE_ACTIVE
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            tile.subtitle = when {
                pc == null -> "No PC"
                mode == "audio" -> "Playing"
                mode == "screen" -> "Mirroring"
                mode == "connecting" -> "Connecting…"
                else -> pc.name
            }
        }
        tile.updateTile()
    }

    private companion object {
        const val STOP_STREAM = "com.projectgraphite.duet.STOP_STREAM"
    }
}
