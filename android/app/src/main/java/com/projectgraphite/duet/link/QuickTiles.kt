package com.projectgraphite.duet.link

import android.content.Intent
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ConnectionStep
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.connectionStep
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.toggleConnection
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.mods.ModsFeature
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.link
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch

class TileFace(val state: Int, val subtitle: UiText)

internal fun tileFace(status: LinkStatus, activeLine: UiText? = null, idleLine: UiText = UiText(R.string.tile_ready)) = when {
    status.state != LinkState.Connected -> TileFace(Tile.STATE_UNAVAILABLE, status.label)
    activeLine != null -> TileFace(Tile.STATE_ACTIVE, activeLine)
    else -> TileFace(Tile.STATE_INACTIVE, idleLine)
}

internal fun connectionFace(status: LinkStatus, pcName: String?) = when (connectionStep(status.state)) {
    ConnectionStep.Unavailable -> TileFace(Tile.STATE_UNAVAILABLE, status.label)
    ConnectionStep.Connect -> TileFace(Tile.STATE_INACTIVE, UiText(R.string.tile_tap_to_connect))
    ConnectionStep.Disconnect -> TileFace(if (status.state == LinkState.Connected) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE, if (status.state == LinkState.Connected) pcName?.let(UiText::verbatim) ?: status.label else status.label)
}

abstract class DuetTileService : TileService() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private var watching: Job? = null

    protected abstract fun faces(link: Link): Flow<TileFace>

    override fun onStartListening() {
        watching = scope.launch {
            faces(link).distinctUntilChanged { old, new -> old.state == new.state && old.subtitle == new.subtitle }.collect { face ->
                qsTile?.apply {
                    state = face.state
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) subtitle = face.subtitle.resolve(this@DuetTileService)
                    updateTile()
                }
            }
        }
    }

    override fun onStopListening() {
        watching?.cancel()
    }

    override fun onDestroy() {
        scope.cancel()
        super.onDestroy()
    }

    protected fun open(action: QuickAction) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            startActivityAndCollapse(action.open(this))
        } else {
            @Suppress("DEPRECATION")
            startActivityAndCollapse(Intent(this, action.activity).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        }
    }

    protected fun quickAction(id: String) = link.features.filter(link::included).flatMap { it.quickActions }.first { it.id == id }
}

class PcScreenTileService : DuetTileService() {
    override fun faces(link: Link) = combine(link.status, feature<PcScreenFeature>().state) { status, screen ->
        tileFace(status, if (screen.showing) UiText(R.string.tile_showing) else if (screen.requested) UiText(R.string.tile_starting) else null)
    }

    override fun onClick() = open(quickAction("pcScreen"))
}

class ClipboardTileService : DuetTileService() {
    override fun faces(link: Link) = link.status.map { tileFace(it) }

    override fun onClick() = open(quickAction("clipboard"))
}

class RingTileService : DuetTileService() {
    override fun faces(link: Link) = combine(link.status, feature<RingFeature>().pcRinging) { status, ringing ->
        tileFace(status, if (ringing) UiText(R.string.tile_ringing) else null)
    }

    override fun onClick() {
        val ring = feature<RingFeature>()
        if (ring.pcRinging.value) ring.ringPc() else quickAction("ring").open(this).send()
    }
}

class ModTileService : DuetTileService() {
    override fun faces(link: Link) = combine(link.status, feature<ModsFeature>().state) { status, mods ->
        when {
            status.state == LinkState.Connected && mods.tile?.running == false -> TileFace(Tile.STATE_UNAVAILABLE, UiText(R.string.tile_app_closed, listOf(mods.tile!!.app)))
            else -> tileFace(status, if (mods.tile?.on == true) UiText(R.string.ui_on) else null)
        }
    }

    override fun onStartListening() {
        qsTile?.label = feature<ModsFeature>().tile.value?.title
        super.onStartListening()
    }

    override fun onClick() = quickAction("mod").open(this).send()
}

class ConnectionTileService : DuetTileService() {
    override fun faces(link: Link) = combine(link.status, link.connectedPc) { status, pc -> connectionFace(status, pc?.name) }

    override fun onClick() = link.toggleConnection()
}
