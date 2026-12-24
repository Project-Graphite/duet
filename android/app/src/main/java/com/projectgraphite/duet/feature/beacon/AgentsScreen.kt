package com.projectgraphite.duet.feature.beacon

import android.text.format.DateUtils
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Text
import androidx.compose.material3.VerticalDivider
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.ui.design.*

@Composable
fun AgentsScreen(feature: BeaconFeature, navigation: PageNavigation) {
    var picked by rememberSaveable { mutableStateOf<String?>(null) }
    BoxWithConstraints(Modifier.fillMaxSize().background(Duet.colors.background)) {
        if (maxWidth < SPLIT_FROM) {
            val sessionId = navigation.argument
            when (sessionId) {
                null -> AgentList(feature, navigation.back, null) { navigation.open("$AGENTS/$it") }
                NEW -> NewAgent(feature, navigation.back) { navigation.back?.invoke() }
                else -> AgentSession(feature, sessionId, navigation.back)
            }
            return@BoxWithConstraints
        }
        val selected = picked ?: navigation.argument
        Row(Modifier.fillMaxSize()) {
            Box(Modifier.width(LIST_WIDTH).fillMaxHeight().consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.End))) {
                AgentList(feature, navigation.back, selected) { picked = it }
            }
            VerticalDivider(color = Duet.colors.outline)
            Box(Modifier.weight(1f).fillMaxHeight().consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.Start))) {
                when (selected) {
                    null -> Box(Modifier.fillMaxSize().safeDrawingPadding(), contentAlignment = Alignment.Center) {
                        EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_pick_session), stringResource(R.string.beacon_pick_session_hint))
                    }
                    NEW -> NewAgent(feature, null) { if (picked == null) navigation.back?.invoke() else picked = null }
                    else -> AgentSession(feature, selected, null)
                }
            }
        }
    }
}

@Composable
private fun AgentList(feature: BeaconFeature, back: (() -> Unit)?, selected: String?, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val link by feature.status.collectAsState()
    val now by rememberNow()
    var allEarlier by rememberSaveable { mutableStateOf(false) }
    val sessions = remember(beacon) { beacon.sessions.associateBy { it.id } }
    val sections = remember(beacon) { beacon.sessionSections() }
    val connected = link.state == LinkState.Connected
    ListScaffold(stringResource(R.string.beacon_agents), back, {
        if (beacon.canStart) IconAction(DuetIcons.plus, stringResource(R.string.beacon_new_agent)) { open(NEW) }
    }) {
        when {
            !connected && sessions.isEmpty() -> item("offline") { EmptyState(DuetIcons.link, link.label.asString(), stringResource(R.string.beacon_offline_hint)) }
            connected && !beacon.available -> item("off") {
                if (beacon.reason == "not-installed") EmptyState(DuetIcons.download, stringResource(R.string.beacon_not_installed), stringResource(R.string.beacon_not_installed_hint))
                else if (beacon.reason == "needs-update") EmptyState(DuetIcons.download, stringResource(R.string.beacon_needs_update), stringResource(R.string.beacon_needs_update_hint))
                else EmptyState(DuetIcons.power, stringResource(R.string.beacon_not_running), stringResource(R.string.beacon_not_running_hint))
            }
            beacon.visibleSessions.isEmpty() && beacon.pending.isEmpty() -> item("empty") {
                EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_no_sessions), stringResource(R.string.beacon_no_sessions_hint)) {
                    if (beacon.canStart) DuetButton(stringResource(R.string.beacon_new_agent), ButtonStyle.Primary, true, icon = DuetIcons.plus) { open(NEW) }
                }
            }
            else -> {
                if (!connected) item("stale") { Text(stringResource(R.string.beacon_last_seen), style = TypeScale.small, color = Duet.colors.textMuted) }
                if (beacon.pending.isNotEmpty()) item("needs") { GroupTitle(stringResource(SessionSection.Attention.title)) }
                items(beacon.pending, key = { "request" + it.id }) { request ->
                    RequestCard(feature, request, sessions[request.sessionId], outcomes[request.id], if (Duet.reducedMotion) Modifier else Modifier.animateItem(),
                        sessions[request.sessionId]?.let { session -> { open(session.id) } })
                }
                SessionSection.entries.forEach { section ->
                    sections[section]?.let { group ->
                        val shown = if (section == SessionSection.Earlier && !allEarlier) group.take(EARLIER) else group
                        item(section.name) {
                            Column(if (Duet.reducedMotion) Modifier else Modifier.animateItem()) {
                                if (section != SessionSection.Attention || beacon.pending.isEmpty()) GroupTitle(stringResource(section.title)) {
                                    if (section == SessionSection.Finished && beacon.available) DuetButton(stringResource(R.string.beacon_clear_finished), ButtonStyle.Quiet, true, compact = true, description = stringResource(R.string.beacon_clear_finished_description)) {
                                        group.forEach { feature.acknowledge(it.id) }
                                    }
                                }
                                CardRows(
                                    shown.map<AgentSession, @Composable () -> Unit> { session -> { SessionLine(session, now, Modifier.semantics { this.selected = session.id == selected }) { open(session.id) } } } +
                                        listOfNotNull(if (shown.size < group.size) { { ActionRow(pluralStringResource(R.plurals.beacon_show_earlier_sessions, group.size - shown.size, group.size - shown.size)) { allEarlier = true } } } else null),
                                )
                            }
                        }
                    }
                }
            }
        }
        if (connected && beacon.limits.isNotEmpty()) item("limits") {
            Column {
                GroupTitle(stringResource(R.string.beacon_limits))
                Card { beacon.limits.forEach { PlanLimit(it, now) } }
            }
        }
    }
}

@Composable
private fun GroupTitle(title: String, action: (@Composable () -> Unit)? = null) {
    Row(Modifier.fillMaxWidth().heightIn(min = Size.touch), verticalAlignment = Alignment.CenterVertically) {
        Text(title, style = TypeScale.label, color = Duet.colors.textMuted, modifier = Modifier.weight(1f).semantics { heading() })
        action?.invoke()
    }
}

@Composable
private fun PlanLimit(limit: AgentLimit, now: Long) = Column(verticalArrangement = Arrangement.spacedBy(Space.s)) {
    Text(limit.name, style = TypeScale.label, maxLines = 1, overflow = TextOverflow.Ellipsis)
    EvenGrid(limit.windows, LIMIT_MIN, Space.l) { window, modifier ->
        Meter(window.name, window.used, window.used >= NEARLY_USED, modifier, window.resetsMs?.takeIf { it > now }?.let { stringResource(R.string.beacon_limit_resets, DateUtils.getRelativeTimeSpanString(it, now, DateUtils.MINUTE_IN_MILLIS).toString().replaceFirstChar(Char::lowercase)) })
    }
}

internal const val AGENTS = "agents"

internal const val NEW = "new"

private val SPLIT_FROM = 720.dp

private val LIST_WIDTH = 360.dp

private val LIMIT_MIN = 110.dp

private const val NEARLY_USED = 80

private const val EARLIER = 4
