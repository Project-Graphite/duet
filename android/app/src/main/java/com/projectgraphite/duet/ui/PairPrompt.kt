package com.projectgraphite.duet.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun PairPrompt(needs: Needs) {
    val context = LocalContext.current
    Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
        Text(stringResource(R.string.home_pair_with_pc), style = TypeScale.display, modifier = Modifier.semantics { heading() })
        if (needs.nearbyMissing) {
            Card(accent = Duet.colors.warning) {
                Text(stringResource(R.string.home_allow_nearby_first), style = TypeScale.headline)
                Text(needs.nearby.why, style = TypeScale.small, color = Duet.colors.textMuted)
                DuetButton(needs.longLabel(needs.nearby), ButtonStyle.Primary, true) { needs.answer(needs.nearby) }
            }
        }
        Card {
            listOf(stringResource(R.string.home_pair_step_open), stringResource(R.string.home_pair_step_choose, DeviceInfo.name(context)), stringResource(R.string.home_pair_step_check)).forEachIndexed { index, text ->
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.size(28.dp).background(Duet.colors.surfaceRaised, CircleShape), contentAlignment = Alignment.Center) { Text("${index + 1}", style = TypeScale.label) }
                    Spacer(Modifier.width(Space.m))
                    Text(text, style = TypeScale.body, modifier = Modifier.weight(1f))
                }
            }
        }
    }
}
