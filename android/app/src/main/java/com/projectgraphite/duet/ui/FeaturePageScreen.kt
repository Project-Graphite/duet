package com.projectgraphite.duet.ui

import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.EmptyState
import com.projectgraphite.duet.ui.design.PageScaffold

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
    PageScaffold(page?.title, back) {
        if (homes != null) EmptyState(DuetIcons.link, stringResource(R.string.ui_not_available), stringResource(R.string.ui_page_back_when_connected))
    }
}
