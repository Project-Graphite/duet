package com.projectgraphite.duet.ui

import android.content.Intent
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ABOUT
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.beacon.BeaconFeature
import com.projectgraphite.duet.feature.beacon.WaitingAgents
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.feature.files.RecentFiles
import com.projectgraphite.duet.feature.info.InfoFeature
import com.projectgraphite.duet.feature.info.PcFacts
import com.projectgraphite.duet.feature.pcremote.PcMediaCard
import com.projectgraphite.duet.feature.pcremote.PcRemoteFeature
import com.projectgraphite.duet.feature.pcremote.pcUnderstandsRemote
import com.projectgraphite.duet.feature.pcscreen.PcDisplaysCard
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.Beside
import com.projectgraphite.duet.ui.design.BrandMark
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.QuickTiles
import com.projectgraphite.duet.ui.design.Reveal
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TwoColumns
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WarningCallout
import com.projectgraphite.duet.ui.design.tapRow
import com.projectgraphite.duet.ui.design.toneColor

@Composable
fun PcTab(link: Link, resumeCount: Int, open: (String) -> Unit) {
    val status by link.status.collectAsState()
    val pc by link.connectedPc.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val needs = rememberNeeds(link, resumeCount, homes)
    var connection by rememberSaveable { mutableStateOf(false) }
    val paired = pcs.isNotEmpty()
    val name = pc?.name ?: pcs.singleOrNull()?.name ?: stringResource(R.string.ui_your_pc_title)
    PageScaffold({ PcHeader(name, status, paired, { connection = true }) { open(SETTINGS) } }, wide = true) {
        Requests(link, homes, status, open)
        if (!paired) return@PageScaffold PairPrompt(needs)
        Reveal(status.state != LinkState.Connected) { NotConnected(link, status, needs) }
        TwoColumns(listOf(
            { PcControls(link, homes, name) },
            { FromPc(link, status.state == LinkState.Connected, open) },
        ))
    }
    if (connection) ConnectionSheet(link, name, resumeCount) { connection = false }
}

@Composable
private fun PcHeader(name: String, status: LinkStatus, paired: Boolean, connection: () -> Unit, settings: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(start = Space.l, end = Space.xs, top = Space.s, bottom = Space.s).heightIn(min = 56.dp), verticalAlignment = Alignment.CenterVertically) {
        Row(
            Modifier.weight(1f).heightIn(min = Size.touch).then(if (paired) Modifier.tapRow(Modifier.clickable(role = Role.Button, onClickLabel = stringResource(R.string.connection_open), onClick = connection)) else Modifier),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            BrandMark(36.dp, status.state == LinkState.Connected && !status.switching)
            Spacer(Modifier.width(Space.m))
            Column(Modifier.weight(1f)) {
                Text(if (paired) name else stringResource(R.string.app_name), style = TypeScale.title, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.semantics { heading() })
                if (paired) StatusText(status.label.asString(), TypeScale.small, toneColor(statusTone(status.state)), maxLines = 1)
            }
        }
        IconAction(DuetIcons.settings, stringResource(R.string.settings_title), tint = Duet.colors.textMuted, onClick = settings)
    }
}

@Composable
private fun Requests(link: Link, homes: List<FeatureHome>, status: LinkStatus, open: (String) -> Unit) {
    val context = LocalContext.current
    val capture by link.capture.waiting.collectAsState()
    val disclosure by link.disclosure.waiting.collectAsState()
    val ring = remember { context.feature<RingFeature>() }
    val ringing by ring.phoneRinging.collectAsState()
    val update by remember { context.feature<UpdatesFeature>() }.state.collectAsState()
    if (ringing) WaitingCard(Waiting(stringResource(R.string.ui_pc_ringing_this_phone), HomeAction(stringResource(R.string.ui_pc_stop_ringing)) { ring.stopRinging() }))
    capture?.let { WaitingCard(Waiting(it, HomeAction(stringResource(R.string.ui_allow)) { link.capture.allow() })) }
    if (disclosure > 0) WaitingCard(Waiting(stringResource(R.string.home_pc_asking_to_share), HomeAction(stringResource(R.string.home_read_and_agree)) { open(DISCLOSURE) }))
    homes.mapNotNull(FeatureHome::waiting).forEach { WaitingCard(it) }
    update?.takeUnless { status.away }?.let { UpdateRow(it, card = true) { open(ABOUT) } }
}

@Composable
private fun WaitingCard(waiting: Waiting) {
    WarningCallout {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
            Text(waiting.title, style = TypeScale.bodyStrong, modifier = Modifier.weight(1f).semantics { heading() })
            ActionButton(waiting.action, ButtonStyle.Primary)
        }
    }
}

@Composable
private fun NotConnected(link: Link, status: LinkStatus, needs: Needs) {
    Card {
        Text((status.detail ?: status.label).asString(), style = TypeScale.body)
        when {
            status.state == LinkState.CouldNotConnect && needs.nearbyMissing -> DuetButton(needs.longLabel(needs.nearby), ButtonStyle.Primary, true) { needs.answer(needs.nearby) }
            else -> DuetButton(stringResource(R.string.home_connect), ButtonStyle.Primary, true) { link.connect() }
        }
    }
}

@Composable
private fun PcControls(link: Link, homes: List<FeatureHome>, name: String) {
    val context = LocalContext.current
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val ongoing by link.ongoing.collectAsState(emptyList())
    val facts by remember { context.feature<InfoFeature>().facts }.collectAsState(PcFacts())
    val screen = remember { context.feature<PcScreenFeature>() }
    Column(verticalArrangement = Arrangement.spacedBy(Space.m)) {
        homes.getOrNull(link.features.indexOf(screen))?.card?.let { card ->
            PcDisplaysCard(screen, card, facts.locked) {
                CardRows(screen.settings.map { setting -> { SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || status.state == LinkState.Connected) { link.settings.change(setting.id, it) } } }, plain = true)
            }
        }
        QuickTiles(homes.flatMap(FeatureHome::quick))
        ongoing.forEach { running ->
            running.describe(name)?.let { text ->
                Card {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Box(Modifier.size(8.dp).background(Duet.colors.positive, CircleShape))
                        Spacer(Modifier.width(Space.m))
                        Text(text, style = TypeScale.body, modifier = Modifier.weight(1f))
                        DuetButton(stringResource(R.string.home_stop), ButtonStyle.Secondary, true, compact = true, description = running.stopLabel) { link.perform(Intent(running.stopAction)) }
                    }
                }
            }
        }
    }
}

@Composable
private fun FromPc(link: Link, connected: Boolean, open: (String) -> Unit) {
    val context = LocalContext.current
    val chosen by link.selection.collectAsState()
    val pcApp by link.connectedPcApp.collectAsState()
    val facts by remember { context.feature<InfoFeature>().facts }.collectAsState(PcFacts())
    val remote = remember { context.feature<PcRemoteFeature>() }
    val agents = remember { context.feature<BeaconFeature>() }
    val files = remember { context.feature<FilesFeature>() }
    Column(verticalArrangement = Arrangement.spacedBy(Space.m)) {
        if (connected && pcUnderstandsRemote(pcApp) && chosen.includes(link.choiceOf(remote))) PcMediaCard(remote)
        if (chosen.includes(link.choiceOf(agents))) WaitingAgents(agents, open)
        if (chosen.includes(link.choiceOf(files))) RecentFiles(files) { open(FilesFeature.FILES) }
        FactsLine(facts)
    }
}

@Composable
private fun FactsLine(facts: PcFacts) {
    val presence = facts.presence ?: return
    var all by rememberSaveable { mutableStateOf(false) }
    val title = stringResource(R.string.info_about_pc)
    Row(
        Modifier.fillMaxWidth().padding(horizontal = Space.s).heightIn(min = Size.touch).tapRow(Modifier.clickable(role = Role.Button, onClickLabel = title) { all = true }),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
    ) {
        StatusText(presence.asString(), TypeScale.small, Duet.colors.textMuted)
        facts.load?.let { StatusText(it.asString(), TypeScale.small, Duet.colors.textMuted) }
    }
    if (all) Sheet(title, { all = false }) {
        CardRows(facts.rows.map { (label, value) ->
            {
                Beside(Modifier.fillMaxWidth(), start = { Text(label.asString(), style = TypeScale.bodyStrong) }) {
                    Text(value.asString(), style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.End)
                }
            }
        }, plain = true)
    }
}

fun statusTone(state: LinkState) = when (state) {
    LinkState.Connected -> Tone.Live
    LinkState.Waiting, LinkState.Connecting, LinkState.Pairing, LinkState.Reconnecting -> Tone.Waiting
    LinkState.CouldNotConnect -> Tone.Trouble
    LinkState.NotPaired, LinkState.Disconnected, LinkState.Stopped -> Tone.Calm
}
