package com.projectgraphite.duet.feature.pcremote

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.LayoutDirection
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun PcMediaCard(feature: PcRemoteFeature) {
    val buttons = listOf(
        Triple(DuetIcons.previous, stringResource(R.string.pcremote_previous_track), "previous"),
        Triple(DuetIcons.play, stringResource(R.string.pcremote_play_pause), "playPause"),
        Triple(DuetIcons.next, stringResource(R.string.pcremote_next_track), "next"),
        Triple(DuetIcons.volumeDown, stringResource(R.string.pcremote_volume_down), "volumeDown"),
        Triple(DuetIcons.volumeMute, stringResource(R.string.pcremote_mute), "mute"),
        Triple(DuetIcons.volumeUp, stringResource(R.string.pcremote_volume_up), "volumeUp"),
    )
    Card {
        Text(stringResource(R.string.pcremote_pc_media), style = TypeScale.headline)
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                buttons.forEach { (icon, description, key) -> IconAction(icon, description, filled = key == "playPause") { feature.press(key) } }
            }
        }
    }
}
