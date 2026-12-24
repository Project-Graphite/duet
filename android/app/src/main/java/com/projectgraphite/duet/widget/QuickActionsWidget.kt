package com.projectgraphite.duet.widget

import android.content.Context
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.LocalContext
import androidx.glance.LocalSize
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.provideContent
import androidx.glance.layout.Alignment
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.text.Text
import androidx.glance.text.TextAlign
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.stagehand.StagehandFeature
import com.projectgraphite.duet.link

private fun sampleActions(context: Context) = listOf(
    WidgetAction("clipboard", context.getString(R.string.action_send_clipboard), R.drawable.ic_widget_clipboard),
    WidgetAction("audio", context.getString(R.string.action_play_phone_audio), R.drawable.ic_widget_speaker),
    WidgetAction("pcScreen", context.getString(R.string.action_show_pc_screen), R.drawable.ic_widget_monitor),
    WidgetAction("ring", context.getString(R.string.action_ring_pc), R.drawable.ic_widget_locate),
)

class QuickActionsWidget : GlanceAppWidget() {
    override val sizeMode = SizeMode.Responsive(setOf(DpSize(180.dp, 56.dp), DpSize(250.dp, 110.dp), DpSize(250.dp, 180.dp)))

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val link = context.link
        provideContent {
            val selection by link.selection.collectAsState()
            val stagehand by context.feature<StagehandFeature>().offered.state.collectAsState()
            QuickActionsContent(link.currentPresence(), remember(selection, stagehand) { link.widgetActions() })
        }
    }

    override suspend fun providePreview(context: Context, widgetCategory: Int) = provideContent { QuickActionsContent(SAMPLE_PRESENCE, sampleActions(context)) }
}

class QuickActionsWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget = QuickActionsWidget()
}

@Composable
internal fun QuickActionsContent(pc: PcPresence, actions: List<WidgetAction>) {
    val height = LocalSize.current.height
    val context = LocalContext.current
    val labelled = height >= 100.dp
    WidgetRoot(openApp()) {
        if (actions.isEmpty()) {
            Caption(context.getString(R.string.widget_no_actions))
            return@WidgetRoot
        }
        Column(GlanceModifier.fillMaxSize(), verticalAlignment = Alignment.CenterVertically) {
            if (height >= 160.dp) {
                Text(pc.pcName.resolve(context), style = widgetText(TITLE), maxLines = 1)
                Caption(pc.label.resolve(context))
                Spacer(GlanceModifier.height(12.dp))
            }
            Row(GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.Top) {
                actions.forEach { action ->
                    Column(GlanceModifier.defaultWeight(), horizontalAlignment = Alignment.CenterHorizontally) {
                        RoundButton(action.icon, action.label, if (pc.connected) quickAction(context, action) else openApp(), pc.connected, 44.dp)
                        if (labelled) {
                            Spacer(GlanceModifier.height(4.dp))
                            Text(action.label, GlanceModifier.padding(horizontal = 2.dp), style = widgetText(CAPTION, if (pc.connected) WidgetColors.text else WidgetColors.faint, TextAlign.Center), maxLines = 2)
                        }
                    }
                }
            }
            if (labelled && !pc.connected) {
                Spacer(GlanceModifier.height(8.dp))
                Caption(context.getString(if (pc.state == LinkState.NotPaired) R.string.widget_pair_to_use else R.string.widget_connect_to_use), modifier = GlanceModifier.fillMaxWidth())
            }
        }
    }
}
