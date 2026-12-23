package com.projectgraphite.duet.feature.beacon

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Text
import androidx.compose.material3.VerticalDivider
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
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
    val motion = !Duet.reducedMotion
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
            beacon.visibleSessions.isEmpty() && beacon.pending.isEmpty() -> item("empty") { EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_no_sessions), stringResource(R.string.beacon_no_sessions_hint)) }
            else -> {
                if (!connected) item("stale") { Text(stringResource(R.string.beacon_last_seen), style = TypeScale.small, color = Duet.colors.textMuted) }
                if (beacon.pending.isNotEmpty()) item("needs") { SectionTitle(stringResource(R.string.beacon_needs_you)) }
                items(beacon.pending, key = { "request" + it.id }) { request ->
                    RequestCard(feature, request, sessions[request.sessionId], outcomes[request.id], if (motion) Modifier.animateItem() else Modifier,
                        sessions[request.sessionId]?.let { session -> { open(session.id) } })
                }
                SessionSection.entries.forEach { section ->
                    sections[section]?.let { group ->
                        item(section.name) { SectionTitle(stringResource(section.title)) }
                        items(group, key = { "session" + it.id }) { session ->
                            SessionRow(session, now, session.id == selected, if (motion) Modifier.animateItem() else Modifier) { open(session.id) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun SessionRow(session: AgentSession, now: Long, selected: Boolean, modifier: Modifier, open: () -> Unit) {
    val tone = toneColour(stateTone(session.state))
    val words = stateWords(session.state).asString()
    val provider = session.provider()
    val progress = session.taskProgress
    Row(
        modifier
            .fillMaxWidth()
            .heightIn(min = 64.dp)
            .clip(Shapes.large)
            .background(if (selected) Duet.colors.surfaceRaised else Duet.colors.surface)
            .border(1.dp, if (selected) Duet.colors.outlineStrong else Duet.colors.surface, Shapes.large)
            .clickable(role = Role.Button, onClickLabel = stringResource(R.string.beacon_open), onClick = open)
            .padding(Space.l),
        verticalAlignment = Alignment.Top,
    ) {
        StateDot(stateTone(session.state), Modifier.padding(top = 7.dp))
        Spacer(Modifier.width(Space.m))
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(session.name.ifEmpty { stringResource(R.string.beacon_session) }, style = TypeScale.body, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                session.lastEventMs?.let { Text(ago(it, now).asString(), style = TypeScale.caption, color = Duet.colors.textFaint, modifier = Modifier.padding(start = Space.s)) }
            }
            Text(
                buildAnnotatedString {
                    withStyle(SpanStyle(color = tone)) { append(words) }
                    append(" · $provider")
                    session.project.takeIf { session.title.isNotEmpty() && it.isNotEmpty() }?.let { append(" · $it") }
                },
                style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            progress?.let { (done, total) -> Text(pluralStringResource(R.plurals.beacon_task_progress, total.toInt(), done, total), style = TypeScale.caption, color = Duet.colors.textMuted) }
            if (session.activity.isNotEmpty() || session.lastMessage.isNotEmpty()) {
                val summary = session.activity.ifEmpty { rememberMarkdown(session.lastMessage).text }
                Text(summary.replace('\n', ' '), style = TypeScale.small, color = Duet.colors.textFaint, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

@Composable
fun AgentsWidget(feature: BeaconFeature, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val first = beacon.pending.firstOrNull()
    WidgetFrame(stringResource(R.string.beacon_agents), DuetIcons.sparkle, onOpen = { open(first?.sessionId?.takeIf { id -> beacon.sessions.any { it.id == id } }?.let { "$AGENTS/$it" } ?: AGENTS) }) {
        Text(
            when {
                !beacon.available -> stringResource(R.string.beacon_widget_not_running)
                beacon.pending.isNotEmpty() -> pluralStringResource(R.plurals.beacon_need_you, beacon.pending.size, beacon.pending.size)
                else -> pluralStringResource(R.plurals.beacon_sessions, beacon.visibleSessions.size, beacon.visibleSessions.size)
            },
            style = TypeScale.headline,
            color = if (beacon.pending.isNotEmpty()) Duet.colors.warning else Duet.colors.text,
        )
        first?.let { Text(stringResource(R.string.beacon_widget_request, ask(it).asString(), gist(it).asString()), style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 2, overflow = TextOverflow.Ellipsis) }
    }
}

private const val AGENTS = "agents"

private const val NEW = "new"

private val SPLIT_FROM = 720.dp

private val LIST_WIDTH = 360.dp
