package com.projectgraphite.duet.ui.design

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R

@Composable
fun Meter(label: String, percent: Int, strained: Boolean, modifier: Modifier, note: String? = null) {
    val share by animateFloatAsState(percent / 100f, motion(Motion.slow), label = "share")
    val ink = if (strained) Duet.colors.warning else Duet.colors.text
    Column(modifier.semantics(mergeDescendants = true) { }, verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Text(label, style = TypeScale.caption, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        StatusText(stringResource(R.string.info_percent, percent), TypeScale.bodyStrong, ink)
        Box(
            Modifier.fillMaxWidth().height(4.dp).background(Duet.colors.surfaceOverlay, CircleShape).drawBehind {
                val filled = size.width * share
                drawRoundRect(ink, Offset(if (layoutDirection == LayoutDirection.Rtl) size.width - filled else 0f, 0f), Size(filled, size.height), CornerRadius(size.height / 2))
            },
        )
        note?.let { Text(it, style = TypeScale.caption, color = Duet.colors.textFaint, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    }
}
