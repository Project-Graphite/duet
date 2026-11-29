package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.EmptyState
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.Skeleton
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.toneColor

@Composable
fun FeaturePageScreen(link: Link, route: String, open: (String) -> Unit, back: (() -> Unit)?) {
    val homes by link.homes.collectAsState(null)
    val status by link.status.collectAsState()
    val page = homes?.flatMap(FeatureHome::pages)?.firstOrNull { it.id == route.substringBefore('/') }
    val watching = page?.watching
    DisposableEffect(watching) {
        watching?.invoke(true)
        onDispose { watching?.invoke(false) }
    }
    val screen = page?.screen
    if (screen != null) return screen(PageNavigation(route.substringAfter('/', "").ifEmpty { null }, open, back))
    PageScaffold(page?.title, back) {
        val items = page?.blocks?.filterIsInstance<Item>().orEmpty()
        when {
            homes != null && page == null -> EmptyState(DuetIcons.link, "Not available right now", "This page is back once your PC is connected.")
            items.isEmpty() && status.state != LinkState.Connected -> Card {
                Text(status.label, style = TypeScale.headline)
                Text("This page fills in once your PC is connected.", style = TypeScale.small, color = Duet.colors.textMuted)
                if (status.state != LinkState.NotPaired) DuetButton("Connect", ButtonStyle.Secondary, true, Modifier.fillMaxWidth()) { link.connect() }
            }
            items.isEmpty() -> Card { Skeleton(listOf(0.5f, 1f, 0.8f, 1f, 0.6f)) }
            else -> CardRows(items.map { item ->
                {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(item.title, style = TypeScale.bodyStrong)
                            item.detail?.takeIf { it.isNotEmpty() }?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) }
                        }
                        item.value?.takeIf { it.isNotEmpty() }?.let { Text(it, style = TypeScale.small, color = toneColor(item.tone), textAlign = TextAlign.End, modifier = Modifier.padding(start = Space.m).weight(1f)) }
                    }
                }
            })
        }
    }
}
