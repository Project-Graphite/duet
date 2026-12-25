package com.projectgraphite.duet.ui

import android.content.Intent
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ABOUT
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.beacon.BeaconFeature
import com.projectgraphite.duet.feature.beacon.BusyAgents
import com.projectgraphite.duet.feature.beacon.WaitingAgents
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.feature.info.InfoFeature
import com.projectgraphite.duet.feature.info.PcFacts
import com.projectgraphite.duet.feature.info.PcStateSheet
import com.projectgraphite.duet.feature.mods.ModsFeature
import com.projectgraphite.duet.feature.pcremote.PcMediaCard
import com.projectgraphite.duet.feature.pcremote.PcRemoteFeature
import com.projectgraphite.duet.feature.pcremote.pcUnderstandsRemote
import com.projectgraphite.duet.feature.pcscreen.PcDisplaysCard
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.ring.RingFeature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.BrandMark
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Chevron
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.QuickActions
import com.projectgraphite.duet.ui.design.QuickSwitches
import com.projectgraphite.duet.ui.design.Reveal
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TwoColumns
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WarningCallout
import com.projectgraphite.duet.ui.design.forwardChevronDegrees
import com.projectgraphite.duet.ui.design.tapRow
import com.projectgraphite.duet.ui.design.toneColor
import kotlinx.coroutines.flow.map

@Composable
fun HomeTab(link: Link, resumeCount: Int, open: (String) -> Unit) {
    val status by link.status.collectAsState()
    val pc by link.connectedPc.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val needs = rememberNeeds(link, resumeCount, homes)
    var connection by rememberSaveable { mutableStateOf(false) }
    val paired = pcs.isNotEmpty()
    val name = pc?.name ?: pcs.singleOrNull()?.name ?: stringResource(R.string.ui_your_pc_title)
    PageScaffold({ HomeHeader(name, status, paired) { connection = true } }, wide = true) {
        Requests(link, homes, status, open)
        if (!paired) return@PageScaffold PairPrompt(needs)
        Reveal(status.state != LinkState.Connected) { NotConnected(link, status, needs) }
        TwoColumns(listOf(
            { PcControls(link, homes, name) },
            { Latest(link, homes, open) },
        ))
    }
    if (connection) ConnectionSheet(link, name, resumeCount) { connection = false }
}

@Composable
private fun HomeHeader(name: String, status: LinkStatus, paired: Boolean, connection: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = Space.s).heightIn(min = Size.bar).then(if (paired) Modifier.tapRow(Modifier.clickable(role = Role.Button, onClickLabel = stringResource(R.string.connection_open), onClick = connection)) else Modifier),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(Space.m),
    ) {
        BrandMark(40.dp, status.state == LinkState.Connected && !status.switching)
        Column(Modifier.weight(1f)) {
            Text(if (paired) name else stringResource(R.string.app_name), style = TypeScale.title, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.semantics { heading() })
            if (paired) StatusText(status.label.asString(), TypeScale.small, toneColor(statusTone(status.state)), maxLines = 1)
        }
        if (paired) Chevron(0f)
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
    val agents = remember { context.feature<BeaconFeature>() }
    val chosen by link.selection.collectAsState()
    if (ringing) WaitingCard(Waiting(stringResource(R.string.ui_pc_ringing_this_phone), HomeAction(stringResource(R.string.ui_pc_stop_ringing)) { ring.stopRinging() }))
    capture?.let { WaitingCard(Waiting(it, HomeAction(stringResource(R.string.ui_allow)) { link.capture.allow() })) }
    if (disclosure > 0) WaitingCard(Waiting(stringResource(R.string.home_pc_asking_to_share), HomeAction(stringResource(R.string.home_read_and_agree)) { open(DISCLOSURE) }))
    homes.mapNotNull(FeatureHome::waiting).forEach { WaitingCard(it) }
    if (chosen.includes(link.choiceOf(agents))) WaitingAgents(agents, open)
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
    val ongoing by link.ongoing.collectAsState(emptyList())
    val facts by remember { context.feature<InfoFeature>().facts }.collectAsState(PcFacts())
    val screen = remember { context.feature<PcScreenFeature>() }
    val remote = remember { context.feature<PcRemoteFeature>() }
    val mods = remember { context.feature<ModsFeature>() }
    val lifecycle = LocalLifecycleOwner.current
    val modKeys by remember { mods.state.map { it.keys.isNotEmpty() } }.collectAsState(false)
    val chosen by link.selection.collectAsState()
    val pcApp by link.connectedPcApp.collectAsState()
    val connected = status.state == LinkState.Connected
    if (modKeys) LaunchedEffect(lifecycle) { lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) { mods.keepCurrent() } }
    Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
        ongoing.forEach { running ->
            running.describe(name)?.let { text ->
                Card {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                        Box(Modifier.size(8.dp).background(Duet.colors.positive, CircleShape))
                        Text(text, style = TypeScale.body, modifier = Modifier.weight(1f))
                        DuetButton(stringResource(R.string.home_stop), ButtonStyle.Secondary, true, compact = true, description = running.stopLabel) { link.perform(Intent(running.stopAction)) }
                    }
                }
            }
        }
        if (connected) homes.getOrNull(link.features.indexOf(screen))?.card?.let { PcDisplaysCard(screen, it, facts.locked) }
        QuickActions(homes.flatMap(FeatureHome::quick))
        QuickSwitches(homes.flatMap(FeatureHome::switches))
        if (connected && pcUnderstandsRemote(pcApp) && chosen.includes(link.choiceOf(remote))) PcMediaCard(remote)
    }
}

@Composable
private fun Latest(link: Link, homes: List<FeatureHome>, open: (String) -> Unit) {
    val context = LocalContext.current
    val chosen by link.selection.collectAsState()
    val facts by remember { context.feature<InfoFeature>().facts }.collectAsState(PcFacts())
    val agents = remember { context.feature<BeaconFeature>() }
    val files = remember { context.feature<FilesFeature>() }
    val history by files.history.collectAsState()
    var details by rememberSaveable { mutableStateOf(false) }
    val last = history.firstOrNull().takeIf { chosen.includes(link.choiceOf(files)) }
    Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
        homes.flatMap(FeatureHome::pages).firstOrNull { it.id == BeaconFeature.PAGE }?.let { BusyAgents(agents, it, open) }
        val rows = listOfNotNull<@Composable () -> Unit>(
            last?.let { file ->
                {
                    Glance(if (file.sent) DuetIcons.upload else DuetIcons.download, stringResource(if (file.sent) R.string.files_sent else R.string.files_received_label), stringResource(R.string.files_recent), file.name) { open(FilesFeature.FILES) }
                }
            },
            facts.presence?.let { presence ->
                {
                    Glance(DuetIcons.info, null, presence.asString(), facts.meters.map { "${it.label.asString()} ${stringResource(R.string.info_percent, it.percent)}" }.joinToString(" · "), if (facts.meters.any { it.strained }) Duet.colors.warning else Duet.colors.textMuted) { details = true }
                }
            },
        )
        if (rows.isNotEmpty()) CardRows(rows)
    }
    if (details) PcStateSheet(facts) { details = false }
}

@Composable
private fun Glance(icon: ImageVector, description: String?, title: String, detail: String, tint: Color = Duet.colors.textMuted, open: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 56.dp).tapRow(Modifier.clickable(role = Role.Button, onClick = open)), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
        DuetIcon(icon, description, tint = Duet.colors.textMuted, size = Size.iconSmall)
        Column(Modifier.weight(1f)) {
            StatusText(title, TypeScale.bodyStrong, Duet.colors.text, maxLines = 1)
            Text(detail, style = TypeScale.small, color = tint, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        Chevron(forwardChevronDegrees())
    }
}

fun statusTone(state: LinkState) = when (state) {
    LinkState.Connected -> Tone.Live
    LinkState.Waiting, LinkState.Connecting, LinkState.Pairing, LinkState.Reconnecting -> Tone.Waiting
    LinkState.CouldNotConnect -> Tone.Trouble
    LinkState.NotPaired, LinkState.Disconnected, LinkState.Stopped -> Tone.Calm
}
