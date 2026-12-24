package com.projectgraphite.duet.feature.beacon

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.*

@Composable
internal fun NewAgent(feature: BeaconFeature, back: (() -> Unit)?, started: () -> Unit) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val outcome = feature.startOutcome(outcomes)
    val confirm = LocalConfirm.current
    var agentPicked by rememberSaveable { mutableStateOf<String?>(null) }
    var folderPicked by rememberSaveable { mutableStateOf<String?>(null) }
    val agent = beacon.agents.firstOrNull { it == agentPicked } ?: beacon.agents.firstOrNull()
    val folder = beacon.folders.firstOrNull { it.path == folderPicked } ?: beacon.folders.firstOrNull()
    DisposableEffect(feature) { onDispose { feature.forgetStart() } }
    LaunchedEffect(outcome?.done) {
        outcome?.done?.let {
            confirm(it)
            started()
        }
    }
    Column(Modifier.fillMaxSize().safeDrawingPadding(), horizontalAlignment = Alignment.CenterHorizontally) {
        TopBar(stringResource(R.string.beacon_new_agent), back, { 1f })
        Column(
            Modifier.weight(1f).widthIn(max = READING_WIDTH).fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = Space.l, vertical = Space.m),
            verticalArrangement = Arrangement.spacedBy(Space.l),
        ) {
            if (!beacon.canStart) {
                EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_cannot_start), stringResource(R.string.beacon_cannot_start_hint))
                return@Column
            }
            if (beacon.agents.size > 1) {
                ChoiceRow(stringResource(R.string.beacon_agent), beacon.agents.map(::agentName), beacon.agents.indexOf(agent), true) { agentPicked = beacon.agents[it] }
            }
            Column(Modifier.selectableGroup()) {
                SectionTitle(stringResource(R.string.beacon_folder), stringResource(R.string.beacon_folder_hint))
                beacon.folders.forEach { known -> RadioRow(known.name, known == folder, detail = known.path) { folderPicked = known.path } }
            }
        }
        if (agent != null && folder != null) {
            val action = stringResource(R.string.beacon_start_description, agentName(agent), folder.name)
            MessageBox(
                feature, BeaconFeature.START, stringResource(R.string.beacon_first_message), stringResource(R.string.beacon_first_message), action, outcome?.busy != true,
                (when {
                    outcome?.busy == true -> stringResource(R.string.beacon_starting) to Duet.colors.textMuted
                    outcome?.error != null -> outcome.error to Duet.colors.danger
                    else -> action to Duet.colors.textMuted
                }).let { note -> { note } },
            ) { feature.start(agent, folder.path, it.text.toString()) }
        }
    }
}
