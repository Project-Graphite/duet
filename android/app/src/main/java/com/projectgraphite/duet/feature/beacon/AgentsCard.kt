package com.projectgraphite.duet.feature.beacon

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleStartEffect
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.ui.design.*

@Composable
fun WaitingAgents(feature: BeaconFeature, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val request = beacon.pending.firstOrNull() ?: return
    val session = beacon.sessions.firstOrNull { it.id == request.sessionId }
    Column(verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        RequestCard(feature, request, session, outcomes[request.id], Modifier, session?.let { { open("$AGENTS/${it.id}") } })
        if (beacon.pending.size > 1) DuetButton(pluralStringResource(R.plurals.beacon_need_you, beacon.pending.size, beacon.pending.size), ButtonStyle.Quiet, true, compact = true) { open(AGENTS) }
    }
}

@Composable
fun AgentsCard(feature: BeaconFeature, page: Page, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val now by rememberNow()
    val latest = remember(beacon) { beacon.latest(SHOWN) }
    LifecycleStartEffect(page.id) {
        page.watching(true)
        onStopOrDispose { page.watching(false) }
    }
    Card(Modifier.pressable(Shapes.large) { open(AGENTS) }) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(page.title, style = TypeScale.headline, modifier = Modifier.weight(1f))
            if (beacon.canStart) IconAction(DuetIcons.plus, stringResource(R.string.beacon_new_agent)) { open("$AGENTS/$NEW") }
            Chevron(forwardChevronDegrees(), size = 18.dp)
        }
        if (latest.isEmpty()) Text(if (beacon.available) stringResource(R.string.beacon_no_sessions) else failure(beacon.reason).asString(), style = TypeScale.small, color = Duet.colors.textMuted)
        else Column { latest.forEach { session -> AgentLine(session, now) { open("$AGENTS/${session.id}") } } }
    }
}

@Composable
private fun AgentLine(session: AgentSession, now: Long, open: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(role = Role.Button, onClickLabel = stringResource(R.string.beacon_open), onClick = open)),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        StateDot(stateTone(session.state))
        Spacer(Modifier.width(Space.m))
        Column(Modifier.weight(1f)) {
            Text(session.name.ifEmpty { stringResource(R.string.beacon_session) }, style = TypeScale.bodyStrong, maxLines = 1, overflow = TextOverflow.Ellipsis)
            StatusText(session.activity.lineSequence().first().ifEmpty { stateWords(session.state).asString() }, TypeScale.small, Duet.colors.textMuted, maxLines = 1)
        }
        session.lastEventMs?.let { Text(ago(it, now).asString(), style = TypeScale.caption, color = Duet.colors.textFaint) }
    }
}

private const val SHOWN = 4
