package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.foundation.layout.Column
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.link.NOTIFICATION_BUTTON
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.ChoiceRow
import com.projectgraphite.duet.ui.design.ActionRow
import com.projectgraphite.duet.ui.design.ConfirmDialog
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.Expandable
import com.projectgraphite.duet.ui.design.NavRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.StatusBadge
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun SettingsScreen(link: Link, resumeCount: Int, open: (String) -> Unit, back: (() -> Unit)?) {
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val stayAvailable by link.preferences.stayAvailable.state.collectAsState()
    val appearance by link.preferences.appearance.state.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val context = LocalContext.current
    val update by remember { context.feature<UpdatesFeature>() }.state.collectAsState()
    val needs = rememberNeeds(link, resumeCount, homes)
    val connected = status.state == LinkState.Connected
    var forgetting by remember { mutableStateOf<PairedPc?>(null) }

    PageScaffold("Settings", back) {
        Section("General", rows = listOfNotNull<@Composable () -> Unit>(
            { ChoiceRow("Theme", Appearance.entries.map(Appearance::label), appearance.ordinal, true) { link.preferences.appearance.set(Appearance.entries[it]) } },
            link.settings.declared(NOTIFICATION_BUTTON)?.let { { SettingRow(it, values[it.id], true, "Shown in Duet's notification.") { value -> link.settings.change(it.id, value) } } },
        ))
        Section("Connection", rows = buildList<@Composable () -> Unit> {
            pcs.forEach { paired ->
                add {
                    Column {
                        Text(paired.name, style = TypeScale.bodyStrong)
                        Text("Paired PC", style = TypeScale.small, color = Duet.colors.textMuted)
                    }
                }
            }
            if (pcs.isEmpty()) add { Text("No paired PC yet.", style = TypeScale.small, color = Duet.colors.textMuted) }
            add { ToggleRow("Stay available", "Keeps Duet reachable in the background.", stayAvailable) { link.preferences.stayAvailable.set(it) } }
            link.settings.declared("link.stopOnLock")?.let { add { SettingRow(it, values[it.id], connected, "Connect to your PC to change this.".takeIf { !connected }) { value -> link.settings.change(it.id, value) } } }
            pcs.forEach { paired -> add { ActionRow("Forget ${paired.name}", danger = true) { forgetting = paired } } }
        })
        val missing = needs.all.filter { it in needs.missing }
        val allowed = needs.all - missing.toSet()
        val (showAllowed, setShowAllowed) = rememberExpanded("permissions.allowed")
        Section("Permissions", needs.hint(missing), buildList<@Composable () -> Unit> {
            missing.forEach { need -> add { NeedRow(need.title, need.why, false, need.optional, needs.label(need)) { needs.answer(need) } } }
            if (allowed.isNotEmpty()) {
                add {
                    Expandable("Allowed (${allowed.size})", showAllowed, { setShowAllowed(!showAllowed) }) {
                        allowed.forEach { need -> NeedRow(need.title, null, true, need.optional, needs.label(need)) { needs.answer(need) } }
                    }
                }
            }
        })
        val extras = homes.flatMap(FeatureHome::extras)
        if (extras.isNotEmpty()) {
            Section("Hands-free extras", "Optional. Set up once from Duet on your PC.", extras.map { extra ->
                {
                    val (more, setMore) = rememberExpanded("extra.${extra.title}")
                    Expandable(
                        extra.title, more, { setMore(!more) },
                        badge = {
                            when (extra.state) {
                                ExtraState.On -> StatusBadge("On", Duet.colors.positive)
                                ExtraState.Off -> StatusBadge("Off", Duet.colors.textMuted)
                                ExtraState.Reset -> StatusBadge("Turned off", Duet.colors.warning)
                            }
                        },
                    ) {
                        if (extra.state == ExtraState.Reset) Text("Turned off since setup. Duet on your PC can turn it back on.", style = TypeScale.small)
                        Text(extra.detail, style = TypeScale.small, color = Duet.colors.textMuted)
                        extra.action?.let { ActionButton(it, ButtonStyle.Secondary, compact = true) }
                    }
                }
            })
        }
        homes.mapNotNull(FeatureHome::extension).forEach { extension ->
            Section(extension.title, extension.warning, extension.toggles.map { { LocalToggleRow(it) } })
        }
        Section("About", rows = listOfNotNull<@Composable () -> Unit>(
            update?.let { { UpdateRow(it) { open(ABOUT) } } },
            { NavRow("About Duet", null) { open(ABOUT) } },
        ))
    }

    forgetting?.let { paired ->
        ConfirmDialog("Forget ${paired.name}?", "Pair again to use it.", "Forget", { forgetting = null }) {
            link.forget(paired.id)
            forgetting = null
        }
    }
}

@Composable
private fun LocalToggleRow(toggle: LocalToggle) {
    val checked by toggle.preference.state.collectAsState()
    ToggleRow(toggle.label, null, checked) { toggle.preference.set(it) }
}
