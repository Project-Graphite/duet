package com.projectgraphite.duet.feature.pcremote

import androidx.annotation.StringRes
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
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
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
import com.projectgraphite.duet.ui.design.Reveal
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.motion

@Composable
fun PcMediaCard(feature: PcRemoteFeature) {
    val track by feature.playing.collectAsState()
    var volume by rememberSaveable { mutableStateOf(false) }
    val appear = fadeIn(motion(Motion.normal)) togetherWith fadeOut(motion(Motion.fast))
    Card {
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
            AnimatedContent(track, Modifier.weight(1f), transitionSpec = { appear }, contentKey = { it?.title to it?.artist }, label = "track") { shown -> Track(shown) }
            if (track == null) Key(feature, DuetIcons.play, R.string.pcremote_play_pause, "playPause", filled = true)
            IconAction(DuetIcons.speaker, stringResource(R.string.pcremote_volume), tint = if (volume) Duet.colors.text else Duet.colors.textMuted) { volume = !volume }
        }
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
            if (track != null) Keys {
                Key(feature, DuetIcons.previous, R.string.pcremote_previous_track, "previous")
                Key(feature, if (track?.playing == true) DuetIcons.pause else DuetIcons.play, R.string.pcremote_play_pause, "playPause", filled = true)
                Key(feature, DuetIcons.next, R.string.pcremote_next_track, "next")
            }
            Reveal(volume) {
                Keys {
                    Key(feature, DuetIcons.volumeDown, R.string.pcremote_volume_down, "volumeDown")
                    Key(feature, DuetIcons.volumeMute, R.string.pcremote_mute, "mute")
                    Key(feature, DuetIcons.volumeUp, R.string.pcremote_volume_up, "volumeUp")
                }
            }
        }
    }
}

@Composable
private fun Keys(keys: @Composable RowScope.() -> Unit) = Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(Space.xl, Alignment.CenterHorizontally), content = keys)

@Composable
private fun Key(feature: PcRemoteFeature, icon: ImageVector, @StringRes description: Int, key: String, filled: Boolean = false) = IconAction(icon, stringResource(description), filled = filled) { feature.press(key) }

@Composable
private fun Track(track: PcTrack?) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
        Box(Modifier.size(48.dp).clip(Shapes.medium).background(Duet.colors.surfaceOverlay), contentAlignment = Alignment.Center) {
            track?.art?.let { Image(it, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) } ?: DuetIcon(DuetIcons.music, null, tint = Duet.colors.textMuted)
        }
        Column(Modifier.weight(1f)) {
            Text(track?.title ?: stringResource(R.string.pcremote_pc_media), style = TypeScale.bodyStrong, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(track?.artist ?: stringResource(R.string.pcremote_nothing_playing), style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}
