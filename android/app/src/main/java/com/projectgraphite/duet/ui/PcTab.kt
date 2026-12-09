package com.projectgraphite.duet.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.info.PC_PAGE
import com.projectgraphite.duet.feature.pcremote.PcMediaWidget
import com.projectgraphite.duet.feature.pcremote.PcRemoteFeature
import com.projectgraphite.duet.feature.pcremote.pcUnderstandsRemote
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Beside
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Expandable
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.Skeleton
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TwoColumns
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WarningCallout
import com.projectgraphite.duet.ui.design.toneColor

@Composable
fun PcTab(link: Link) {
    val context = LocalContext.current
    val status by link.status.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val values by link.settings.values.collectAsState()
    val pcApp by link.connectedPcApp.collectAsState()
    val ring = remember { context.feature<RingFeature>() }
    val phoneRinging by ring.phoneRinging.collectAsState()
    val pcRinging by ring.pcRinging.collectAsState()
    val chosen by link.selection.collectAsState()
    val remote = remember { context.feature<PcRemoteFeature>() }
    val ringOffered = chosen.includes(link.choiceOf(ring))
    val pcScreen = remember { link.features.filterIsInstance<PcScreenFeature>().first() }
    val card = homes.getOrNull(link.features.indexOf(pcScreen))?.card
    val items = homes.flatMap(FeatureHome::pages).firstOrNull { it.id == PC_PAGE }?.blocks?.filterIsInstance<Item>().orEmpty()
    val connected = status.state == LinkState.Connected
    val deviceRows = listOf(stringResource(R.string.ui_pc_row_name), stringResource(R.string.ui_pc_row_windows), stringResource(R.string.ui_pc_row_up_for), stringResource(R.string.ui_pc_row_duet))
    val ringPc = stringResource(R.string.ui_pc_ring_pc)
    val stopRingingPc = stringResource(R.string.ui_pc_stop_ringing_pc)
    val unavailable = status.unavailable?.asString()
    PageScaffold(stringResource(R.string.ui_pc_page_title), null, wide = true) {
        if (!connected) {
            if (phoneRinging && ringOffered) RingingBanner(ring)
            Card {
                Text(status.label.asString(), style = TypeScale.headline)
                Text(stringResource(R.string.ui_pc_fills_in), style = TypeScale.small, color = Duet.colors.textMuted)
                if (status.state != LinkState.NotPaired) DuetButton(stringResource(R.string.home_connect), ButtonStyle.Secondary, true) { link.connect() }
            }
            return@PageScaffold
        }
        TwoColumns(listOf(
            {
                Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
                    if (chosen.includes(link.choiceOf(pcScreen))) Card {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                            DuetIcon(DuetIcons.monitor, null, tint = card?.let { toneColor(it.tone) } ?: Duet.colors.textMuted)
                            Text(stringResource(R.string.ui_pc_screen), style = TypeScale.headline)
                        }
                        if (card == null) {
                            Text(stringResource(R.string.ui_pc_waiting), style = TypeScale.small, color = Duet.colors.textMuted)
                        } else {
                            val action = card.actions.first()
                            StatusText(action.unavailable ?: card.state, TypeScale.body, toneColor(card.tone))
                            card.detail?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) }
                            ActionButton(action, ButtonStyle.Primary, showReason = false)
                            if (action.unavailable == null) {
                                val (open, setOpen) = rememberExpanded("pcscreen.stream")
                                Expandable(stringResource(R.string.ui_pc_stream_settings), open, { setOpen(!open) }) {
                                    pcScreen.settings.forEach { setting -> SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || connected) { link.settings.change(setting.id, it) } }
                                }
                            }
                        }
                    }
                    if (phoneRinging && ringOffered) RingingBanner(ring)
                    if (ringOffered) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                        ActionButton(HomeAction(if (pcRinging) stopRingingPc else ringPc, unavailable, if (pcRinging) null else stringResource(R.string.ui_pc_ringing_your_pc)) { ring.ringPc() }, ButtonStyle.Secondary, Modifier.weight(1f), showReason = false)
                        ActionButton(HomeAction(stringResource(R.string.ui_pc_lock_pc), unavailable, stringResource(R.string.ui_pc_locked)) { ring.lockPc() }, ButtonStyle.Secondary, Modifier.weight(1f), showReason = false)
                    }
                    if (pcUnderstandsRemote(pcApp) && chosen.includes(link.choiceOf(remote))) PcMediaWidget(remote)
                }
            },
            {
                Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
                    if (items.isEmpty()) {
                        Card { Skeleton(listOf(0.5f, 1f, 0.8f, 1f, 0.6f)) }
                    } else {
                        Section(stringResource(R.string.ui_pc_live), rows = items.filter { it.title !in deviceRows }.map { itemRow(it) })
                        Section(stringResource(R.string.ui_pc_device), rows = items.filter { it.title in deviceRows }.map { itemRow(it) })
                    }
                }
            },
        ))
    }
}

@Composable
private fun RingingBanner(ring: RingFeature) {
    WarningCallout {
        Text(stringResource(R.string.ui_pc_ringing_this_phone), style = TypeScale.bodyStrong)
        DuetButton(stringResource(R.string.ui_pc_stop_ringing), ButtonStyle.Secondary, true) { ring.stopRinging() }
    }
}

private fun itemRow(item: Item): @Composable () -> Unit = {
    Beside(Modifier.fillMaxWidth(), start = { Text(item.title, style = TypeScale.bodyStrong) }) {
        item.value?.takeIf { it.isNotEmpty() }?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.End) }
    }
}
