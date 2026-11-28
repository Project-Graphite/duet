package com.projectgraphite.duet.feature.files

import android.text.format.DateUtils
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.ui.ScreenHeader
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame

@Composable
fun FilesScreen(feature: FilesFeature, navigation: PageNavigation) {
    val context = LocalContext.current
    val history by feature.history.collectAsState()
    val link by feature.status.collectAsState()
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        LazyColumn(
            Modifier.widthIn(max = 640.dp).fillMaxWidth().safeDrawingPadding(),
            contentPadding = PaddingValues(Space.l),
            verticalArrangement = Arrangement.spacedBy(Space.s),
        ) {
            item("header") { ScreenHeader("Files", navigation.back) }
            item("send") {
                Column(Modifier.padding(bottom = Space.m), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                    DuetButton("Send a file", ButtonStyle.Primary, link.state == LinkState.Connected, Modifier.fillMaxWidth(), icon = DuetIcons.upload) { feature.sendFiles(context) }
                    Text("Files from your PC are saved to Downloads/Duet.", style = TypeScale.small, color = Duet.colors.textMuted)
                }
            }
            if (history.isEmpty()) {
                item("empty") { Text("Nothing sent or received yet.", style = TypeScale.body, color = Duet.colors.textMuted, modifier = Modifier.padding(top = Space.xl)) }
            }
            items(history, key = { "${it.at}:${it.name}:${it.sent}" }) { transfer ->
                Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = Modifier.animateItem()) {
                    Row(
                        Modifier
                            .fillMaxWidth()
                            .heightIn(min = 64.dp)
                            .clip(Shapes.large)
                            .then(if (transfer.uri != null) Modifier.clickable(role = Role.Button, onClickLabel = "Open") { feature.openReceived(context, transfer) } else Modifier)
                            .padding(horizontal = Space.l, vertical = Space.m),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Box(Modifier.size(40.dp).background(if (transfer.sent) Duet.colors.accentSoft else Duet.colors.accent2Soft, CircleShape), contentAlignment = Alignment.Center) {
                            DuetIcon(if (transfer.sent) DuetIcons.upload else DuetIcons.download, tint = if (transfer.sent) Duet.colors.accent else Duet.colors.accent2, size = 20.dp)
                        }
                        Spacer(Modifier.width(Space.m))
                        Column(Modifier.weight(1f)) {
                            Text(transfer.name, style = TypeScale.bodyStrong, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            Text(
                                "${if (transfer.sent) "Sent" else "Received"} · ${DateUtils.getRelativeTimeSpanString(transfer.at, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS)}",
                                style = TypeScale.small,
                                color = Duet.colors.textMuted,
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun RecentFilesWidget(feature: FilesFeature, open: (String) -> Unit) {
    val history by feature.history.collectAsState()
    WidgetFrame("Recent files", DuetIcons.folder, onOpen = { open("files") }) {
        if (history.isEmpty()) Text("Nothing yet", style = TypeScale.small, color = Duet.colors.textMuted)
        history.take(RECENT).forEach { transfer ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                DuetIcon(if (transfer.sent) DuetIcons.upload else DuetIcons.download, tint = if (transfer.sent) Duet.colors.accent else Duet.colors.accent2, size = 16.dp)
                Spacer(Modifier.width(Space.s))
                Text(transfer.name, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

private const val RECENT = 3
