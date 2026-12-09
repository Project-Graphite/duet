package com.projectgraphite.duet.feature.media

import android.graphics.BitmapFactory
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.runtime.CompositionLocalProvider
import com.projectgraphite.duet.R
import androidx.compose.ui.res.stringResource
import android.util.Base64
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun NowPlayingWidget(feature: MediaFeature) {
    val now by feature.playing.collectAsState()
    val playing = now ?: return
    val cover = remember(playing.art) {
        playing.art?.let { Base64.decode(it, Base64.NO_WRAP) }?.let { BitmapFactory.decodeByteArray(it, 0, it.size) }?.asImageBitmap()
    }
    WidgetFrame(stringResource(R.string.media_phone_media), DuetIcons.music, onOpen = null) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(56.dp).clip(Shapes.medium).background(Duet.colors.surfaceRaised), contentAlignment = Alignment.Center) {
                if (cover != null) Image(cover, contentDescription = null, contentScale = ContentScale.Crop, modifier = Modifier.size(56.dp)) else DuetIcon(DuetIcons.music, null, tint = Duet.colors.textMuted)
            }
            Spacer(Modifier.width(Space.m))
            Column(Modifier.weight(1f)) {
                Text(playing.title, style = TypeScale.bodyStrong, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(listOf(playing.artist, playing.app).filter(String::isNotBlank).joinToString(" · "), style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
            CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                Row {
                    IconAction(DuetIcons.previous, stringResource(R.string.media_previous)) { feature.control("previous") }
                    IconAction(if (playing.playing) DuetIcons.pause else DuetIcons.play, stringResource(if (playing.playing) R.string.media_pause else R.string.media_play), filled = true) { feature.control(if (playing.playing) "pause" else "play") }
                    IconAction(DuetIcons.next, stringResource(R.string.media_next)) { feature.control("next") }
                }
            }
        }
    }
}