package com.projectgraphite.duet.feature.info

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.text.style.TextOverflow
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Skeleton
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun PcWidget(lines: List<String>, open: (String) -> Unit) {
    WidgetFrame("PC", DuetIcons.monitor, onOpen = { open("pc") }) {
        if (lines.isEmpty()) Skeleton(listOf(1f, 0.7f))
        lines.forEachIndexed { index, line ->
            Text(line, style = if (index == 0) TypeScale.small else TypeScale.caption, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}
