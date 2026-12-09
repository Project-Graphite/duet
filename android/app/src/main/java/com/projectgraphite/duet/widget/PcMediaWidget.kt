package com.projectgraphite.duet.widget

import android.content.Context
import androidx.compose.runtime.Composable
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
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.RowScope
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.width
import androidx.glance.text.Text
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.link

class PcMediaGlanceWidget : GlanceAppWidget() {
    override val sizeMode = SizeMode.Responsive(setOf(DpSize(180.dp, 56.dp), DpSize(250.dp, 110.dp), DpSize(250.dp, 180.dp)))

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val presence = context.link.presence()
        provideContent { PcMediaContent(presence) }
    }

    override suspend fun providePreview(context: Context, widgetCategory: Int) = provideContent { PcMediaContent(SAMPLE_PRESENCE) }
}

class PcMediaWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget = PcMediaGlanceWidget()
}

@Composable
private fun RowScope.Cell(content: @Composable () -> Unit) = Box(GlanceModifier.defaultWeight(), contentAlignment = Alignment.Center) { content() }

@Composable
private fun PcMediaButton(icon: Int, description: String, key: String, pc: PcPresence, size: Int = 48) =
    RoundButton(icon, description, if (pc.connected) pcMediaKey(key) else openApp(), pc.connected, size.dp)

@Composable
internal fun PcMediaContent(pc: PcPresence) {
    val context = LocalContext.current
    val height = LocalSize.current.height
    WidgetRoot(openApp()) {
        Column(GlanceModifier.fillMaxSize(), verticalAlignment = Alignment.CenterVertically) {
            if (height >= 100.dp) {
                Row(GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    WidgetIcon(R.drawable.ic_widget_monitor, null, WidgetColors.muted, 20.dp)
                    Spacer(GlanceModifier.width(8.dp))
                    Column {
                        Text(context.getString(R.string.widget_pc_media_label), style = widgetText(TITLE), maxLines = 1)
                        Caption(if (pc.state == LinkState.NotPaired) context.getString(R.string.widget_pair_in_duet) else if (pc.connected) pc.pcName.resolve(context) else pc.label.resolve(context))
                    }
                }
                Spacer(GlanceModifier.height(12.dp))
            }
            Row(GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Cell { PcMediaButton(R.drawable.ic_widget_previous, context.getString(R.string.widget_previous_track), "previous", pc) }
                Cell { PcMediaButton(R.drawable.ic_widget_play, context.getString(R.string.widget_play_pause), "playPause", pc) }
                Cell { PcMediaButton(R.drawable.ic_widget_next, context.getString(R.string.widget_next_track), "next", pc) }
            }
            if (height >= 160.dp) {
                Spacer(GlanceModifier.height(8.dp))
                Row(GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Cell { PcMediaButton(R.drawable.ic_widget_volume_down, context.getString(R.string.widget_volume_down), "volumeDown", pc, 40) }
                    Cell { PcMediaButton(R.drawable.ic_widget_volume_up, context.getString(R.string.widget_volume_up), "volumeUp", pc, 40) }
                }
            }
        }
    }
}
