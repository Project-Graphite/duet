package com.projectgraphite.duet.feature.pcremote

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.WidgetFrame

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun PcMediaWidget(feature: PcRemoteFeature) {
    val buttons = listOf(
        Triple(DuetIcons.previous, "Previous track", "previous"),
        Triple(DuetIcons.play, "Play or pause", "playPause"),
        Triple(DuetIcons.next, "Next track", "next"),
        Triple(DuetIcons.volumeDown, "Volume down", "volumeDown"),
        Triple(DuetIcons.volumeMute, "Mute", "mute"),
        Triple(DuetIcons.volumeUp, "Volume up", "volumeUp"),
    )
    WidgetFrame("PC media", DuetIcons.monitor, onOpen = null) {
        FlowRow(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            buttons.chunked(3).forEach { row ->
                Row(Modifier.weight(1f), horizontalArrangement = Arrangement.SpaceEvenly) {
                    row.forEach { (icon, description, key) -> IconAction(icon, description) { feature.press(key) } }
                }
            }
        }
    }
}
