package com.projectgraphite.duet.ui

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.Note
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.toneColor

@Composable
fun FeaturePageScreen(link: Link, route: String, open: (String) -> Unit, back: (() -> Unit)?) {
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
        if (homes != null && page == null) Text("Not available right now.", style = TypeScale.body, color = Duet.colors.textMuted)
        page?.blocks?.filterIsInstance<Note>()?.forEach { Text(it.text, style = TypeScale.body, color = Duet.colors.textMuted) }
        page?.blocks?.filterIsInstance<Item>()?.takeIf { it.isNotEmpty() }?.let { items ->
            CardRows(items.map { item ->
                {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(item.title, style = TypeScale.bodyStrong)
                            item.detail?.takeIf { it.isNotEmpty() }?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) }
                        }
                        item.value?.takeIf { it.isNotEmpty() }?.let { Text(it, style = TypeScale.small, color = toneColor(item.tone), modifier = Modifier.padding(start = Space.m)) }
                    }
                }
            })
        }
    }
}
