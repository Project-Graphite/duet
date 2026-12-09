package com.projectgraphite.duet.feature.pcremote

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.runtime.CompositionLocalProvider
import com.projectgraphite.duet.R
import androidx.compose.ui.res.stringResource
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
        Triple(DuetIcons.previous, stringResource(R.string.pcremote_previous_track), "previous"),
        Triple(DuetIcons.play, stringResource(R.string.pcremote_play_pause), "playPause"),
        Triple(DuetIcons.next, stringResource(R.string.pcremote_next_track), "next"),
        Triple(DuetIcons.volumeDown, stringResource(R.string.pcremote_volume_down), "volumeDown"),
        Triple(DuetIcons.volumeMute, stringResource(R.string.pcremote_mute), "mute"),
        Triple(DuetIcons.volumeUp, stringResource(R.string.pcremote_volume_up), "volumeUp"),
    )
    WidgetFrame(stringResource(R.string.pcremote_pc_media), DuetIcons.monitor, onOpen = null) {
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
            FlowRow(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                buttons.chunked(3).forEach { row ->
                    Row(Modifier.weight(1f), horizontalArrangement = Arrangement.SpaceEvenly) {
                        row.forEach { (icon, description, key) -> IconAction(icon, description) { feature.press(key) } }
                    }
                }
            }
        }
    }
}
