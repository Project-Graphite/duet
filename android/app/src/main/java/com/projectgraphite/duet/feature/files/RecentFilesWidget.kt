package com.projectgraphite.duet.feature.files

import androidx.compose.runtime.getValue
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun RecentFilesWidget(feature: FilesFeature, open: (String) -> Unit) {
    val history by feature.history.collectAsState()
    WidgetFrame("Recent files", DuetIcons.folder, onOpen = { open("files") }) {
        if (history.isEmpty()) Text("No files yet", style = TypeScale.small, color = Duet.colors.textMuted)
        history.take(RECENT).forEach { transfer ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                DuetIcon(if (transfer.sent) DuetIcons.upload else DuetIcons.download, tint = Duet.colors.textMuted, size = 16.dp)
                Spacer(Modifier.width(Space.s))
                Text(transfer.name, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
            }
        }
    }
}

private const val RECENT = 3
