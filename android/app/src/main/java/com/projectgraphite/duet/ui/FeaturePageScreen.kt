package com.projectgraphite.duet.ui

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.Note
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.core.link.Link

@Composable
fun FeaturePageScreen(link: Link, route: String, open: (String) -> Unit, back: () -> Unit) {
    val homes by link.homes.collectAsState(null)
    val page = homes?.flatMap(FeatureHome::pages)?.firstOrNull { it.id == route.substringBefore('/') }
    val watching = page?.watching
    DisposableEffect(watching) {
        watching?.invoke(true)
        onDispose { watching?.invoke(false) }
    }
    val screen = page?.screen
    if (screen != null) return screen(PageNavigation(route.substringAfter('/', "").ifEmpty { null }, open, back))
    PageScaffold(page?.title ?: "", back) {
        if (homes != null && page == null) Text("Not available right now.", style = Graphite.Body, color = Graphite.Muted)
        page?.blocks?.forEach { block ->
            when (block) {
                is Note -> Text(block.text, style = Graphite.Body, color = Graphite.Muted)
                is Item -> Card {
                    ItemRow(block.title, null, badge = block.value?.takeIf { it.isNotEmpty() }?.let { value -> { StatusBadge(value, toneColor(block.tone)) } })
                    block.detail?.takeIf { it.isNotEmpty() }?.let { Text(it, style = Graphite.Small, color = Graphite.Muted) }
                }
            }
        }
    }
}
