package com.projectgraphite.duet.link

import android.service.quicksettings.TileService
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.streaming.StreamingFeature

class AudioTileService : TileService() {
    override fun onStartListening() {
        qsTile?.let(feature<StreamingFeature>()::showOn)
    }

    override fun onClick() = feature<StreamingFeature>().onTileClick()
}
