package com.projectgraphite.duet.feature.files

import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Chevron
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.forwardChevronDegrees
import com.projectgraphite.duet.ui.design.pressable

@Composable
fun RecentFiles(feature: FilesFeature, open: () -> Unit) {
    val history by feature.history.collectAsState()
    if (history.isEmpty()) return
    Card(Modifier.pressable(Shapes.large, onClick = open)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.files_recent), style = TypeScale.headline, modifier = Modifier.weight(1f))
            Chevron(forwardChevronDegrees(), size = 18.dp)
        }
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
