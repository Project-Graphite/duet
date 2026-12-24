package com.projectgraphite.duet.ui

import androidx.annotation.StringRes
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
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
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureChoice
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.beacon.BeaconFeature
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.DuetSwitch
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.SectionTitle
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.TwoColumns
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WarningCallout
import com.projectgraphite.duet.ui.design.tapRow
import com.projectgraphite.duet.ui.design.toneColor

internal class Shared(val choice: String, val icon: ImageVector, @StringRes val detail: Int, val module: String? = null)

private val FROM_PHONE = listOf(
    Shared("notifications", DuetIcons.bell, R.string.sharing_notifications, "notifications"),
    Shared("messages", DuetIcons.message, R.string.sharing_messages, "messages"),
    Shared("calls", DuetIcons.call, R.string.sharing_calls, "calls"),
    Shared("photos", DuetIcons.image, R.string.sharing_photos, "photos"),
    Shared("files", DuetIcons.folder, R.string.sharing_files, "storage"),
    Shared("clipboard", DuetIcons.clipboard, R.string.sharing_clipboard, "clipboard"),
    Shared("screen", DuetIcons.screen, R.string.sharing_screen, "screen"),
    Shared("audio", DuetIcons.speaker, R.string.sharing_audio, "audio"),
    Shared("camera", DuetIcons.camera, R.string.sharing_camera, "camera"),
    Shared("media", DuetIcons.music, R.string.sharing_media),
    Shared("apps", DuetIcons.apps, R.string.sharing_apps),
    Shared("dnd", DuetIcons.moon, R.string.sharing_dnd, "dnd"),
)

private val FROM_PC = listOf(
    Shared("pcScreen", DuetIcons.monitor, R.string.sharing_pc_screen),
    Shared("pcRemote", DuetIcons.play, R.string.sharing_pc_remote),
    Shared("ring", DuetIcons.locate, R.string.sharing_ring),
    Shared("agents", DuetIcons.sparkle, R.string.sharing_agents),
)

internal val SHARED = FROM_PHONE + FROM_PC

@Composable
fun SharingScreen(link: Link, resumeCount: Int, open: (String) -> Unit, back: () -> Unit) {
    val homes by link.homes.collectAsState(emptyList())
    val pcs by link.trust.pcs.collectAsState()
    val agents by remember { link.features.filterIsInstance<BeaconFeature>().first() }.offered.state.collectAsState()
    val needs = rememberNeeds(link, resumeCount, homes)
    val name = pcs.singleOrNull()?.name ?: stringResource(R.string.ui_your_pc_title)
    var shown by rememberSaveable { mutableStateOf<String?>(null) }
    PageScaffold(stringResource(R.string.sharing_title), back, wide = true) {
        Text(stringResource(R.string.sharing_note, name), style = TypeScale.body, color = Duet.colors.textMuted)
        PermissionCard(needs) { open(PERMISSIONS) }
        TwoColumns(listOf(
            { SharedRows(link, homes, needs, FROM_PHONE) { shown = it } },
            {
                Column {
                    SectionTitle(stringResource(R.string.sharing_from_pc, name))
                    SharedRows(link, homes, needs, FROM_PC.filter { agents || it.choice != "agents" }) { shown = it }
                }
            },
        ))
    }
    FROM_PHONE.firstOrNull { it.choice == shown }?.let { feature ->
        Sheet(stringResource(link.choices.first { it.id == feature.choice }.title), { shown = null }) { FeatureBody(link, homes, needs, feature.module.orEmpty(), feature.icon) }
    }
}

@Composable
private fun PermissionCard(needs: Needs, all: () -> Unit) {
    val setup = needs.wanted + needs.pending(needs.all).filter { !it.optional && !it.wanted }
    val first = setup.firstOrNull() ?: return
    WarningCallout {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
            Column(Modifier.weight(1f)) {
                Text(first.title, style = TypeScale.bodyStrong)
                Text(first.why, style = TypeScale.small, color = Duet.colors.textMuted)
            }
            DuetButton(needs.label(first), ButtonStyle.Primary, true) { needs.answer(first) }
        }
        if (setup.size > 1) DuetButton(pluralStringResource(R.plurals.sharing_more_permissions, setup.size - 1, setup.size - 1), ButtonStyle.Quiet, true, compact = true, onClick = all)
    }
}

@Composable
private fun SharedRows(link: Link, homes: List<FeatureHome>, needs: Needs, features: List<Shared>, show: (String) -> Unit) {
    val chosen by link.selection.collectAsState()
    CardRows(features.map { feature ->
        {
            val choice = link.choices.first { it.id == feature.choice }
            val on = chosen.includes(choice)
            val home = homes.getOrNull(link.features.indexOfFirst { it.module?.id == feature.module })?.takeIf { feature.module != null && on }
            SharedRow(link, feature, choice, on, home, home?.needs?.firstOrNull { it in needs.missing && !it.optional && !it.onFirstUse }) { show(feature.choice) }
        }
    })
}

@Composable
private fun SharedRow(link: Link, feature: Shared, choice: FeatureChoice, on: Boolean, home: FeatureHome?, missing: Need?, show: () -> Unit) {
    val title = stringResource(choice.title)
    val card = home?.card
    val opens = feature.module != null && on
    Row(
        Modifier.fillMaxWidth().heightIn(min = 60.dp).then(if (opens) Modifier.tapRow(Modifier.clickable(role = Role.Button, onClick = show)) else Modifier),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(Space.m),
    ) {
        DuetIcon(feature.icon, null, tint = if (on) Duet.colors.text else Duet.colors.textFaint)
        Column(Modifier.weight(1f).padding(vertical = Space.xs)) {
            Text(title, style = TypeScale.bodyStrong, color = if (on) Duet.colors.text else Duet.colors.textMuted)
            when {
                missing != null -> StatusText(stringResource(R.string.sharing_waiting_permission), TypeScale.small, Duet.colors.warning)
                card != null && card.tone != Tone.Calm -> StatusText(card.state, TypeScale.small, toneColor(card.tone))
                else -> StatusText(stringResource(feature.detail), TypeScale.small, Duet.colors.textMuted)
            }
        }
        DuetSwitch(title, on) { link.select(choice, it) }
    }
}
