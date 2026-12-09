package com.projectgraphite.duet.widget

import android.content.Context
import androidx.compose.runtime.Composable
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.LocalContext
import androidx.glance.LocalSize
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.provideContent
import androidx.glance.background
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.width
import androidx.glance.text.Text
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ConnectionStep
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.connectionStep
import com.projectgraphite.duet.link

internal val SAMPLE_PRESENCE = PcPresence(LinkState.Connected, UiText(R.string.link_connected_route, listOf(UiText(R.string.route_wifi))), UiText(R.string.widget_sample_pc), RouteKind.WiFi)

class StatusWidget : GlanceAppWidget() {
    override val sizeMode = SizeMode.Responsive(setOf(DpSize(110.dp, 56.dp), DpSize(180.dp, 110.dp)))

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val presence = context.link.presence()
        provideContent { StatusContent(presence) }
    }

    override suspend fun providePreview(context: Context, widgetCategory: Int) = provideContent { StatusContent(SAMPLE_PRESENCE) }
}

class StatusWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget = StatusWidget()
}

private fun RouteKind.icon() = when (this) {
    RouteKind.WiFi -> R.drawable.ic_widget_wifi
    RouteKind.Bluetooth -> R.drawable.ic_widget_bluetooth
    RouteKind.Away -> R.drawable.ic_widget_signal
}

@Composable
internal fun StatusContent(pc: PcPresence) {
    val context = LocalContext.current
    val roomy = LocalSize.current.height >= 100.dp
    val step = connectionStep(pc.state)
    WidgetRoot(openApp()) {
        Column(GlanceModifier.fillMaxSize(), verticalAlignment = Alignment.CenterVertically) {
            Row(GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                WidgetIcon(R.drawable.ic_stat_duet, null, WidgetColors.text, 22.dp)
                Spacer(GlanceModifier.width(8.dp))
                Column(GlanceModifier.defaultWeight()) {
                    Text(pc.pcName.resolve(context), style = widgetText(TITLE), maxLines = 1)
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Dot(pc.state.dot())
                        Spacer(GlanceModifier.width(6.dp))
                        Text(pc.label.resolve(context), style = widgetText(BODY, WidgetColors.muted), maxLines = 1)
                    }
                }
                pc.route?.let { WidgetIcon(it.icon(), context.getString(it.label), WidgetColors.muted, 20.dp) }
            }
            if (roomy && step != ConnectionStep.Unavailable) {
                Spacer(GlanceModifier.height(12.dp))
                Box(
                    GlanceModifier.fillMaxWidth().background(WidgetColors.raised).cornerRadius(20.dp).padding(vertical = 10.dp).clickable(toggleConnection()),
                    contentAlignment = Alignment.Center,
                ) { Text(context.getString(if (step == ConnectionStep.Connect) R.string.notif_action_connect else R.string.notif_action_disconnect), style = widgetText(BODY)) }
            }
        }
    }
}
