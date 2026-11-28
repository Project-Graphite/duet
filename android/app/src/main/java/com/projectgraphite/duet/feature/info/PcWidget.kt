package com.projectgraphite.duet.feature.info

import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Skeleton
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun PcWidget(rows: List<Pair<String, String>>, open: (String) -> Unit) {
    WidgetFrame("PC", DuetIcons.monitor, onOpen = { open("pc") }) {
        val shown = rows.filter { (label, _) -> label in SUMMARY }
        if (shown.isEmpty()) Skeleton(listOf(1f, 0.7f))
        shown.forEach { (label, value) ->
            Row {
                Text(label, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1)
                Spacer(Modifier.width(Space.s))
                Text(value, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.End, modifier = Modifier.weight(1f))
            }
        }
    }
}

private val SUMMARY = setOf("Battery", "Up for")