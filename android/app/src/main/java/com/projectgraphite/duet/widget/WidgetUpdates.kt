package com.projectgraphite.duet.widget

import android.content.Context
import android.os.Build
import androidx.glance.appwidget.GlanceAppWidgetManager
import com.projectgraphite.duet.BuildConfig
import androidx.glance.appwidget.updateAll
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.stagehand.StagehandFeature
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.FlowPreview
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.debounce
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch

object WidgetUpdates {
    private const val SETTLE_MILLIS = 300L

    @OptIn(FlowPreview::class)
    fun watch(context: Context, link: Link) {
        CoroutineScope(SupervisorJob() + Dispatchers.Default).launch {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.VANILLA_ICE_CREAM) publishPreviews(context, link)
            combine(link.presences(), link.selection, link.features.filterIsInstance<StagehandFeature>().first().offered.state, ::Triple)
                .distinctUntilChanged()
                .debounce(SETTLE_MILLIS)
                .collect {
                    StatusWidget().updateAll(context)
                    QuickActionsWidget().updateAll(context)
                    PcMediaGlanceWidget().updateAll(context)
                }
        }
    }

    private suspend fun publishPreviews(context: Context, link: Link) {
        val published = link.preferences.flag("widgetPreviews.${BuildConfig.VERSION_CODE}", false)
        if (published.state.value) return
        val manager = GlanceAppWidgetManager(context)
        val results = listOf(StatusWidgetReceiver::class, QuickActionsWidgetReceiver::class, PcMediaWidgetReceiver::class).map { manager.setWidgetPreviews(it) }
        if (results.all { it == GlanceAppWidgetManager.SET_WIDGET_PREVIEWS_RESULT_SUCCESS }) published.set(true)
    }
}
