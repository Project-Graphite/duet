package com.projectgraphite.duet.link

import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import com.projectgraphite.duet.link

class AudioTileService : TileService() {
    override fun onStartListening() = refresh()

    override fun onClick() {
        val link = link
        if (link.connectedPc.value == null) return
        link.requestStream(if (link.stream.value.mode == "idle") "audio" else "stop")
    }

    private fun refresh() {
        val tile = qsTile ?: return
        val pc = link.connectedPc.value
        val mode = link.stream.value.mode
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
}
