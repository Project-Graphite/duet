package com.projectgraphite.duet.link

import android.service.quicksettings.TileService
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.audio.AudioFeature

class AudioTileService : TileService() {
    override fun onStartListening() {
        qsTile?.let(feature<AudioFeature>()::showOn)
    }

    override fun onClick() = feature<AudioFeature>().onTileClick()
}
