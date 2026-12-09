package com.projectgraphite.duet.widget

import android.app.Activity
import androidx.annotation.DrawableRes
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.link.Link

internal data class PcPresence(val state: LinkState, val label: UiText, val pcName: UiText, val route: RouteKind?) {
    val connected get() = state == LinkState.Connected
}

internal fun presence(status: LinkStatus, connected: PairedPc?, pcs: List<PairedPc>, route: RouteKind?) =
    PcPresence(status.state, status.label, (connected?.name ?: pcs.singleOrNull()?.name)?.let(UiText::verbatim) ?: UiText(if (pcs.isEmpty()) R.string.widget_pc_name_unpaired else R.string.widget_pc_name_generic), route)

internal fun Link.presence() = presence(status.value, connectedPc.value, trust.pcs.value, connectedRoute.value)

internal class WidgetAction(val id: String, val label: String, @DrawableRes val icon: Int, val activity: Class<out Activity>? = null)

internal val WIDGET_ACTION_ICONS = linkedMapOf(
    "clipboard" to R.drawable.ic_widget_clipboard,
    "audio" to R.drawable.ic_widget_speaker,
    "pcScreen" to R.drawable.ic_widget_monitor,
    "ring" to R.drawable.ic_widget_locate,
)

internal fun widgetActions(offered: List<QuickAction>) =
    WIDGET_ACTION_ICONS.mapNotNull { (id, icon) -> offered.firstOrNull { it.id == id }?.let { WidgetAction(id, it.label, icon, it.activity) } }

internal fun Link.widgetActions() = widgetActions(features.filter(::included).flatMap { it.quickActions })
