package com.projectgraphite.duet.feature.info

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Beside
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Chevron
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.EvenGrid
import com.projectgraphite.duet.ui.design.Motion
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.forwardChevronDegrees
import com.projectgraphite.duet.ui.design.motion
import com.projectgraphite.duet.ui.design.pressable

@Composable
fun PcStateCard(facts: PcFacts) {
    val presence = facts.presence ?: return
    var all by rememberSaveable { mutableStateOf(false) }
    val title = stringResource(R.string.info_about_pc)
    Card(Modifier.pressable(Shapes.large, onClickLabel = title) { all = true }) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            StatusText(presence.asString(), TypeScale.headline, Duet.colors.text, Modifier.weight(1f))
            Chevron(forwardChevronDegrees(), size = 18.dp)
        }
        EvenGrid(facts.meters, METER_MIN, Space.l) { meter, modifier -> Meter(meter, modifier) }
    }
    if (all) Sheet(title, { all = false }) {
        CardRows(facts.rows.map { (label, value) ->
            {
                Beside(Modifier.fillMaxWidth(), start = { Text(label.asString(), style = TypeScale.bodyStrong) }) {
                    Text(value.asString(), style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.End)
                }
            }
        }, plain = true)
    }
}

@Composable
private fun Meter(meter: PcMeter, modifier: Modifier) {
    val share by animateFloatAsState(meter.percent / 100f, motion(Motion.slow), label = "share")
    val ink = if (meter.strained) Duet.colors.warning else Duet.colors.text
    Column(modifier.semantics(mergeDescendants = true) { }, verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Text(meter.label.asString(), style = TypeScale.caption, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        StatusText(stringResource(R.string.info_percent, meter.percent), TypeScale.bodyStrong, ink)
        Box(
            Modifier.fillMaxWidth().height(4.dp).background(Duet.colors.surfaceOverlay, CircleShape).drawBehind {
                val filled = size.width * share
                drawRoundRect(ink, Offset(if (layoutDirection == LayoutDirection.Rtl) size.width - filled else 0f, 0f), Size(filled, size.height), CornerRadius(size.height / 2))
            },
        )
    }
}

private val METER_MIN = 60.dp
