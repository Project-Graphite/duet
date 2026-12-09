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
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun RecentFilesWidget(feature: FilesFeature, open: (String) -> Unit) {
    val history by feature.history.collectAsState()
    WidgetFrame(stringResource(R.string.files_recent), DuetIcons.folder, onOpen = { open("files") }) {
        if (history.isEmpty()) Text(stringResource(R.string.files_none_yet), style = TypeScale.small, color = Duet.colors.textMuted)
        history.take(RECENT).forEach { transfer ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                DuetIcon(if (transfer.sent) DuetIcons.upload else DuetIcons.download, stringResource(if (transfer.sent) R.string.files_sent else R.string.files_received_label), tint = Duet.colors.textMuted, size = 16.dp)
                Spacer(Modifier.width(Space.s))
                Text(transfer.name, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
            }
        }
    }
}

private const val RECENT = 3
