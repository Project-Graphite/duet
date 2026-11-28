package com.projectgraphite.duet.feature.info

import androidx.compose.foundation.layout.Row
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.style.TextOverflow
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun PcWidget(name: String, rows: List<Pair<String, String>>, open: (String) -> Unit) {
    WidgetFrame("PC", DuetIcons.monitor, onOpen = { open("pc") }) {
        Text(name, style = TypeScale.headline, maxLines = 1, overflow = TextOverflow.Ellipsis)
        val shown = rows.filter { (label, _) -> label in SUMMARY }
        if (shown.isEmpty()) Text("Waiting for details", style = TypeScale.small, color = Duet.colors.textMuted)
        shown.forEach { (label, value) ->
            Row {
                Text(label, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.weight(1f))
                Text(value, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

private val SUMMARY = setOf("Battery", "Up for")
