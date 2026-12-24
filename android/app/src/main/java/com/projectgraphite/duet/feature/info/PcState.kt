package com.projectgraphite.duet.feature.info

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Beside
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.EvenGrid
import com.projectgraphite.duet.ui.design.Meter
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun PcStateSheet(facts: PcFacts, dismiss: () -> Unit) = Sheet(stringResource(R.string.info_about_pc), dismiss) {
    Column(verticalArrangement = Arrangement.spacedBy(Space.m)) {
        EvenGrid(facts.meters, METER_MIN, Space.l) { meter, modifier -> Meter(meter.label.asString(), meter.percent, meter.strained, modifier.padding(bottom = Space.s)) }
        CardRows(facts.rows.map { (label, value) ->
            {
                Beside(Modifier.fillMaxWidth(), start = { Text(label.asString(), style = TypeScale.small, color = Duet.colors.textMuted) }) {
                    Text(value.asString(), style = TypeScale.body, textAlign = TextAlign.End)
                }
            }
        }, plain = true)
    }
}

private val METER_MIN = 60.dp
