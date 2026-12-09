package com.projectgraphite.duet.feature.updates

import com.projectgraphite.duet.R
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.ui.design.*

import android.content.Intent
import android.provider.Settings
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import com.projectgraphite.duet.core.LinkState

@Composable
fun UpdateRow(state: UpdateState, card: Boolean = false, onClick: () -> Unit) {
    if (card) NavCard(if (state.phase == UpdatePhase.Offered) stringResource(R.string.updates_available) else headline(state).asString(), null, onClick = onClick)
    else NavRow(headline(state).asString(), state.version.takeIf { state.phase != UpdatePhase.Offered }, onClick = onClick)
}

@Composable
fun UpdateCard(feature: UpdatesFeature) {
    val context = LocalContext.current
    val state by feature.state.collectAsState()
    val status by feature.status.collectAsState()
    DisposableEffect(feature) { onDispose(feature::seen) }
    if (status.away) {
        Card {
            Text(stringResource(R.string.updates_title), style = TypeScale.headline)
            Text(stringResource(R.string.needs_local), style = TypeScale.small, color = Duet.colors.textMuted)
        }
        return
    }
    val update = state ?: return
    val connected = status.state == LinkState.Connected
    Card {
        Text(headline(update).asString(), style = TypeScale.headline, modifier = Modifier.semantics { heading(); liveRegion = LiveRegionMode.Polite })
        if (update.phase != UpdatePhase.Offered && update.phase != UpdatePhase.Updated) Text(stringResource(R.string.updates_duet_version, update.version), style = TypeScale.small, color = Duet.colors.textMuted)
        if (update.phase == UpdatePhase.Downloading) {
            Box(Modifier.fillMaxWidth().height(4.dp).background(Duet.colors.surfaceRaised, CircleShape)) {
                Box(Modifier.fillMaxWidth(update.percent / 100f).fillMaxHeight().background(Duet.colors.text, CircleShape))
            }
            Text(sizeLine(update.received, update.size).asString(), style = TypeScale.small, color = Duet.colors.textMuted)
        }
        update.reason?.takeIf { update.phase == UpdatePhase.Failed }?.let { Text(it, style = TypeScale.small, color = Duet.colors.danger) }
        if (update.notes.isNotEmpty() && update.phase != UpdatePhase.Updated) {
            Text(stringResource(R.string.updates_whats_new), style = TypeScale.small, color = Duet.colors.textMuted)
            Text(update.notes, style = TypeScale.small)
        }
        when {
            update.phase == UpdatePhase.Ready && !update.allowed -> {
                Text(stringResource(R.string.updates_allow_install), style = TypeScale.small)
                DuetButton(stringResource(R.string.updates_open_settings), ButtonStyle.Primary, true) {
                    context.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, "package:${context.packageName}".toUri()))
                }
            }
            update.phase == UpdatePhase.Ready && update.confirm -> DuetButton(stringResource(R.string.updates_install), ButtonStyle.Primary, true, onClick = feature::confirm)
            update.phase == UpdatePhase.Offered || update.phase == UpdatePhase.Failed -> {
                DuetButton(stringResource(if (update.phase == UpdatePhase.Offered) R.string.updates_download_install else R.string.updates_try_again), ButtonStyle.Primary, connected, onClick = feature::update)
                if (!connected) Text(stringResource(R.string.updates_connect), style = TypeScale.small, color = Duet.colors.textMuted)
            }
        }
    }
}
