package com.projectgraphite.duet.feature.screen

import android.service.quicksettings.TileService
import com.projectgraphite.duet.feature

class ScreenTileService : TileService() {
    override fun onStartListening() {
        qsTile?.let(feature<ScreenFeature>()::showOn)
    }

    override fun onClick() = feature<ScreenFeature>().onTileClick()
}
