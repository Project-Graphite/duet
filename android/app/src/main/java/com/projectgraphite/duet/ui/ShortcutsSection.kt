package com.projectgraphite.duet.ui

import android.app.StatusBarManager
import android.appwidget.AppWidgetManager
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.drawable.Icon
import android.os.Build
import android.service.quicksettings.TileService
import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.res.stringResource
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.core.content.ContextCompat
import androidx.compose.ui.graphics.vector.ImageVector
import com.projectgraphite.duet.R
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.mods.ModsFeature
import com.projectgraphite.duet.feature.screen.ScreenTileService
import com.projectgraphite.duet.link.AudioTileService
import com.projectgraphite.duet.link.ClipboardTileService
import com.projectgraphite.duet.link.ConnectionTileService
import com.projectgraphite.duet.link.PcScreenTileService
import com.projectgraphite.duet.link.ModTileService
import com.projectgraphite.duet.link.RingTileService
import com.projectgraphite.duet.ui.design.ActionRow
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.LocalConfirm
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.widget.PcMediaWidgetReceiver
import com.projectgraphite.duet.widget.QuickActionsWidgetReceiver
import com.projectgraphite.duet.widget.StatusWidgetReceiver

private class TileEntry(@StringRes val label: Int, val service: Class<out TileService>, val icon: ImageVector, @DrawableRes val drawable: Int)

private class WidgetEntry(@StringRes val label: Int, val receiver: Class<*>, val icon: ImageVector)

private val TILES = listOf(
    TileEntry(R.string.ui_tile_pc_connection, ConnectionTileService::class.java, DuetIcons.link, R.drawable.ic_widget_link),
    TileEntry(R.string.ui_tile_send_clipboard, ClipboardTileService::class.java, DuetIcons.clipboard, R.drawable.ic_widget_clipboard),
    TileEntry(R.string.ui_tile_show_pc_screen, PcScreenTileService::class.java, DuetIcons.monitor, R.drawable.ic_widget_monitor),
    TileEntry(R.string.ui_tile_ring_pc, RingTileService::class.java, DuetIcons.locate, R.drawable.ic_widget_locate),
    TileEntry(R.string.tile_mod, ModTileService::class.java, DuetIcons.power, R.drawable.ic_widget_power),
    TileEntry(R.string.ui_tile_play_phone_audio, AudioTileService::class.java, DuetIcons.speaker, R.drawable.ic_stat_duet),
    TileEntry(R.string.ui_tile_show_phone_screen, ScreenTileService::class.java, DuetIcons.screen, R.drawable.ic_stat_duet),
)

private val WIDGETS = listOf(
    WidgetEntry(R.string.ui_shortcuts_widget_connection, StatusWidgetReceiver::class.java, DuetIcons.signal),
    WidgetEntry(R.string.ui_shortcuts_widget_quick_actions, QuickActionsWidgetReceiver::class.java, DuetIcons.dashboard),
    WidgetEntry(R.string.ui_shortcuts_widget_pc_media, PcMediaWidgetReceiver::class.java, DuetIcons.music),
)

private fun Context.on(entry: Class<*>) = packageManager.getComponentEnabledSetting(ComponentName(this, entry)) != PackageManager.COMPONENT_ENABLED_STATE_DISABLED

private fun Context.canAddTiles() = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU

private fun Context.canPinWidgets() = getSystemService(AppWidgetManager::class.java).isRequestPinAppWidgetSupported

fun Context.canOfferShortcuts() = canAddTiles() || canPinWidgets()

private enum class Picking { Tiles, Widgets }

@Composable
fun ShortcutsSection() {
    val context = LocalContext.current
    val confirm = LocalConfirm.current
    var picking by rememberSaveable { mutableStateOf<Picking?>(null) }
    val tiles = remember { TILES.filter { context.on(it.service) } }
    val widgets = remember { WIDGETS.filter { context.on(it.receiver) } }
    Section(stringResource(R.string.ui_shortcuts_title), rows = listOf {
        Column(Modifier.padding(vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
            Text(stringResource(R.string.ui_shortcuts_detail), style = TypeScale.small, color = Duet.colors.textMuted)
            Row(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                if (context.canAddTiles()) DuetButton(stringResource(R.string.ui_shortcuts_add_tile), ButtonStyle.Secondary, true, compact = true) { picking = Picking.Tiles }
                if (context.canPinWidgets()) DuetButton(stringResource(R.string.ui_shortcuts_add_widget), ButtonStyle.Secondary, true, compact = true) { picking = Picking.Widgets }
            }
        }
    })
    when (picking) {
        Picking.Tiles -> Sheet(stringResource(R.string.ui_shortcuts_add_tile_title), { picking = null }) { close ->
            tiles.forEach { tile ->
                val label = context.feature<ModsFeature>().tile.value?.title?.takeIf { tile.service == ModTileService::class.java } ?: stringResource(tile.label)
                val notAdded = stringResource(R.string.ui_shortcuts_tile_not_added)
                val added = stringResource(R.string.ui_shortcuts_tile_added, label)
                ActionRow(label, tile.icon) {
                    context.getSystemService(StatusBarManager::class.java).requestAddTileService(
                        ComponentName(context, tile.service), label, Icon.createWithResource(context, tile.drawable), ContextCompat.getMainExecutor(context),
                    ) { result -> confirm(if (result == StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_NOT_ADDED) notAdded else added) }
                    close()
                }
            }
        }
        Picking.Widgets -> Sheet(stringResource(R.string.ui_shortcuts_add_widget_title), { picking = null }) { close ->
            widgets.forEach { widget ->
                ActionRow(stringResource(widget.label), widget.icon) {
                    context.getSystemService(AppWidgetManager::class.java).requestPinAppWidget(ComponentName(context, widget.receiver), null, null)
                    close()
                }
            }
        }
        null -> Unit
    }
}
