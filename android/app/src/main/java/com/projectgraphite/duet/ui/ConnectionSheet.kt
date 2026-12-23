package com.projectgraphite.duet.ui

import android.os.Build
import android.text.format.Formatter
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.link.AwayChoice
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.mobileBytesThisMonth
import com.projectgraphite.duet.core.protocol.BluetoothState
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Motion
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.motion
import com.projectgraphite.duet.ui.design.toneColor
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

@Composable
fun ConnectionSheet(link: Link, name: String, resumeCount: Int, dismiss: () -> Unit) {
    val context = LocalContext.current
    val status by link.status.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val network by link.localNetwork.collectAsState()
    val bluetooth by link.bluetooth.state.collectAsState()
    val bonded by link.bluetooth.pairedWithComputer.collectAsState()
    val away by link.away.all.collectAsState()
    val onMobile by link.preferences.awayOnMetered.state.collectAsState()
    val saving by link.preferences.saveMobileData.state.collectAsState()
    val used by produceState<Long?>(null, resumeCount) {
        value = if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) null else withContext(Dispatchers.IO) { mobileBytesThisMonth(context) }
    }
    val route = status.route.takeIf { status.state == LinkState.Connected }
    val anyAway = pcs.any { away[it.id]?.on == true }
    val relay = pcs.firstNotNullOfOrNull { away[it.id]?.takeIf { choice -> choice.on }?.relay }
    Sheet(name, dismiss) { close ->
        StatusText(status.label.asString(), TypeScale.small, toneColor(statusTone(status.state)), Modifier.padding(bottom = Space.s))
        RouteRow(
            DuetIcons.wifi, stringResource(R.string.route_wifi), route == RouteKind.WiFi,
            stringResource(if (route == RouteKind.WiFi) R.string.connection_in_use else if (network) R.string.connection_wifi_not_here else R.string.connection_wifi_off),
        )
        RouteRow(
            DuetIcons.bluetooth, stringResource(R.string.route_bluetooth), route == RouteKind.Bluetooth,
            stringResource(
                when {
                    route == RouteKind.Bluetooth -> R.string.connection_bluetooth_in_use
                    bluetooth != BluetoothState.Ready -> R.string.connection_bluetooth_off
                    !bonded -> R.string.connection_bluetooth_not_paired
                    else -> R.string.connection_bluetooth_ready
                },
            ),
        )
        RouteRow(
            DuetIcons.link, stringResource(R.string.connection_internet), route == RouteKind.Away,
            when {
                !anyAway -> stringResource(R.string.settings_away_off_detail)
                relay != null -> stringResource(R.string.connection_through, relay.host)
                else -> stringResource(R.string.connection_direct)
            },
        )
        CardRows(buildList<@Composable () -> Unit> {
            pcs.forEach { paired ->
                val choice = away[paired.id] ?: AwayChoice()
                add {
                    ToggleRow(
                        if (pcs.size == 1) stringResource(R.string.settings_away_mode) else stringResource(R.string.settings_away_mode_for, paired.name),
                        stringResource(R.string.connection_away_detail), choice.dials, choice.on,
                    ) { link.setAway(paired.id, it) }
                }
            }
            add {
                ToggleRow(
                    stringResource(R.string.connection_mobile), used?.let { stringResource(R.string.settings_save_mobile_used, Formatter.formatShortFileSize(context, it)) }, onMobile, anyAway,
                ) { link.preferences.awayOnMetered.set(it) }
            }
            add { ToggleRow(stringResource(R.string.settings_save_mobile), stringResource(R.string.settings_save_mobile_detail), saving) { link.preferences.saveMobileData.set(it) } }
        }, plain = true)
        val connect = status.state == LinkState.Disconnected || status.state == LinkState.Stopped
        DuetButton(stringResource(if (connect) R.string.home_connect else R.string.home_disconnect), if (connect) ButtonStyle.Primary else ButtonStyle.Secondary, true, Modifier.fillMaxWidth().padding(top = Space.s)) {
            if (connect) link.connect() else link.disconnect()
            close()
        }
    }
}

@Composable
private fun RouteRow(icon: ImageVector, title: String, current: Boolean, detail: String) {
    val fill by animateColorAsState(if (current) Duet.colors.surfaceRaised else Color.Transparent, motion(Motion.fast), label = "fill")
    Row(
        Modifier.fillMaxWidth().heightIn(min = 60.dp).background(fill, Shapes.medium).padding(horizontal = Space.m, vertical = Space.s).semantics(mergeDescendants = true) { selected = current },
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(Space.m),
    ) {
        DuetIcon(icon, null, tint = if (current) Duet.colors.text else Duet.colors.textMuted)
        Column(Modifier.weight(1f)) {
            Text(title, style = TypeScale.bodyStrong, color = if (current) Duet.colors.text else Duet.colors.textMuted)
            StatusText(detail, TypeScale.small, Duet.colors.textMuted)
        }
        if (current) DuetIcon(DuetIcons.check, null, tint = Duet.colors.positive)
    }
}
