package com.projectgraphite.duet.feature.files

import com.projectgraphite.duet.core.NEEDS_LOCAL
import android.text.format.DateUtils
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.EmptyState
import com.projectgraphite.duet.ui.design.ListRow
import com.projectgraphite.duet.ui.design.ListScaffold
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun FilesScreen(feature: FilesFeature, navigation: PageNavigation) {
    val context = LocalContext.current
    val history by feature.history.collectAsState()
    val link by feature.status.collectAsState()
    ListScaffold("Files", navigation.back) {
        item("send") {
            Column(Modifier.padding(bottom = Space.m), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                DuetButton("Send a file", ButtonStyle.Primary, link.state == LinkState.Connected && !link.away, Modifier.fillMaxWidth(), icon = DuetIcons.upload) { feature.sendFiles(context) }
                Text(if (link.away) NEEDS_LOCAL else "Files from your PC are saved to Downloads/Duet.", style = TypeScale.small, color = Duet.colors.textMuted)
            }
        }
        if (history.isEmpty()) item("empty") { EmptyState(DuetIcons.folder, "No files yet", "Files you send or receive show up here.") }
        items(history, key = { "${it.at}:${it.name}:${it.sent}" }) { transfer ->
            ListRow(
                if (transfer.sent) DuetIcons.upload else DuetIcons.download,
                transfer.name,
                "${if (transfer.sent) "Sent" else "Received"} · ${DateUtils.getRelativeTimeSpanString(transfer.at, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS)}",
                Modifier.animateItem(),
                onClick = transfer.uri?.let { { feature.openReceived(context, transfer) } },
            )
        }
    }
}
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
