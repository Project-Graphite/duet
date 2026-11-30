package com.projectgraphite.duet.feature.updates

import com.projectgraphite.duet.core.NEEDS_LOCAL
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
    if (card) NavCard(if (state.phase == UpdatePhase.Offered) "Update available" else headline(state), null, onClick = onClick)
    else NavRow(headline(state), state.version.takeIf { state.phase != UpdatePhase.Offered }, onClick = onClick)
}

@Composable
fun UpdateCard(feature: UpdatesFeature) {
    val context = LocalContext.current
    val state by feature.state.collectAsState()
    val status by feature.status.collectAsState()
    DisposableEffect(feature) { onDispose(feature::seen) }
    if (status.away) {
        Card {
            Text("Updates", style = TypeScale.headline)
            Text(NEEDS_LOCAL, style = TypeScale.small, color = Duet.colors.textMuted)
        }
        return
    }
    val update = state ?: return
    val connected = status.state == LinkState.Connected
    Card {
        Text(headline(update), style = TypeScale.headline, modifier = Modifier.semantics { heading(); liveRegion = LiveRegionMode.Polite })
        if (update.phase != UpdatePhase.Offered && update.phase != UpdatePhase.Updated) Text("Duet ${update.version}", style = TypeScale.small, color = Duet.colors.textMuted)
        if (update.phase == UpdatePhase.Downloading) {
            Box(Modifier.fillMaxWidth().height(4.dp).background(Duet.colors.surfaceRaised, CircleShape)) {
                Box(Modifier.fillMaxWidth(update.percent / 100f).fillMaxHeight().background(Duet.colors.text, CircleShape))
            }
            Text(sizeLine(update.received, update.size), style = TypeScale.small, color = Duet.colors.textMuted)
        }
        update.reason?.takeIf { update.phase == UpdatePhase.Failed }?.let { Text(it, style = TypeScale.small, color = Duet.colors.danger) }
        if (update.notes.isNotEmpty() && update.phase != UpdatePhase.Updated) {
            Text("What's new", style = TypeScale.small, color = Duet.colors.textMuted)
            Text(update.notes, style = TypeScale.small)
        }
        when {
            update.phase == UpdatePhase.Ready && !update.allowed -> {
                Text("Allow Duet to install apps, then come back.", style = TypeScale.small)
                DuetButton("Open settings", ButtonStyle.Primary, true) {
                    context.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, "package:${context.packageName}".toUri()))
                }
            }
            update.phase == UpdatePhase.Ready && update.confirm -> DuetButton("Install", ButtonStyle.Primary, true, onClick = feature::confirm)
            update.phase == UpdatePhase.Offered || update.phase == UpdatePhase.Failed -> {
                DuetButton(if (update.phase == UpdatePhase.Offered) "Download and install" else "Try again", ButtonStyle.Primary, connected, onClick = feature::update)
                if (!connected) Text("Connect to your PC to update.", style = TypeScale.small, color = Duet.colors.textMuted)
            }
        }
    }
}
