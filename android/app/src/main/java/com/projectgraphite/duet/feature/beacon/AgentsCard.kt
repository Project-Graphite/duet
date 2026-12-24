package com.projectgraphite.duet.feature.beacon

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.pluralStringResource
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
fun BusyAgents(feature: BeaconFeature, page: Page, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val now by rememberNow()
    val busy = remember(beacon) { beacon.busy().take(SHOWN) }
    LifecycleStartEffect(page.id) {
        page.watching(true)
        onStopOrDispose { page.watching(false) }
    }
    if (beacon.available && busy.isNotEmpty()) Section(page.title, rows = busy.map { session -> { SessionLine(session, now) { open("$AGENTS/${session.id}") } } })
}

private const val SHOWN = 3
