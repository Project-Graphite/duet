package com.projectgraphite.duet.feature.pcremote

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.Motion
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.motion

@Composable
fun PcMediaCard(feature: PcRemoteFeature) {
    val track by feature.playing.collectAsState()
    val buttons = listOf(
        Triple(DuetIcons.previous, stringResource(R.string.pcremote_previous_track), "previous"),
        Triple(if (track?.playing == true) DuetIcons.pause else DuetIcons.play, stringResource(R.string.pcremote_play_pause), "playPause"),
        Triple(DuetIcons.next, stringResource(R.string.pcremote_next_track), "next"),
        Triple(DuetIcons.volumeDown, stringResource(R.string.pcremote_volume_down), "volumeDown"),
        Triple(DuetIcons.volumeMute, stringResource(R.string.pcremote_mute), "mute"),
        Triple(DuetIcons.volumeUp, stringResource(R.string.pcremote_volume_up), "volumeUp"),
    )
    val appear = fadeIn(motion(Motion.normal)) togetherWith fadeOut(motion(Motion.fast))
    Card {
        AnimatedContent(track, transitionSpec = { appear }, contentKey = { it?.title to it?.artist }, label = "track") { shown ->
            if (shown == null) Text(stringResource(R.string.pcremote_pc_media), style = TypeScale.headline, modifier = Modifier.fillMaxWidth())
            else Track(shown)
        }
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                buttons.forEach { (icon, description, key) -> IconAction(icon, description, filled = key == "playPause") { feature.press(key) } }
            }
        }
    }
}

@Composable
private fun Track(track: PcTrack) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
        Box(Modifier.size(64.dp).clip(Shapes.medium).background(Duet.colors.surfaceOverlay), contentAlignment = Alignment.Center) {
            track.art?.let { Image(it, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) } ?: DuetIcon(DuetIcons.music, null, tint = Duet.colors.textMuted)
        }
        Column(Modifier.weight(1f)) {
            Text(track.title, style = TypeScale.headline, maxLines = 2, overflow = TextOverflow.Ellipsis)
            if (track.artist.isNotEmpty()) Text(track.artist, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}
