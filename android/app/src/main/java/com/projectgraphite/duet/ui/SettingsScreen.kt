package com.projectgraphite.duet.ui

import com.projectgraphite.duet.core.NEEDS_LOCAL
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.link.AWAY_MODE
import com.projectgraphite.duet.core.link.RELAY_URL
import com.projectgraphite.duet.core.link.relayAddress
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.link.NOTIFICATION_BUTTON
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.ChoiceRow
import com.projectgraphite.duet.ui.design.ConfirmDialog
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.animatedSize
import com.projectgraphite.duet.ui.design.Expandable
import com.projectgraphite.duet.ui.design.ItemRow
import com.projectgraphite.duet.ui.design.NavRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.SectionTitle
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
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
        Group("Appearance") {
            ChoiceRow("Theme", Appearance.entries.map(Appearance::label), appearance.ordinal, true) { link.preferences.appearance.set(Appearance.entries[it]) }
        }
        Group("Connection") {
            ToggleRow("Stay available", "Keeps Duet reachable in the background.", stayAvailable) { link.preferences.stayAvailable.set(it) }
            link.settings.declared("link.stopOnLock")?.let { SettingRow(it, values[it.id], connected, "Connect to your PC to change this.".takeIf { !connected }) { value -> link.settings.change(it.id, value) } }
            link.settings.declared(AWAY_MODE)?.let { setting ->
                val address = values[RELAY_URL]?.content.orEmpty()
                val valid = relayAddress(address, BuildConfig.DEBUG) != null
                val detail = when {
                    address.isEmpty() -> "No relay address yet."
                    !valid -> "Invalid relay address."
                    !connected -> "Connect to your PC to change this."
                    else -> "Stay connected over the internet when the phone and PC are on different networks."
                }
                SettingRow(setting, values[setting.id], connected && valid, detail) { link.settings.change(setting.id, it) }
                if (valid) ItemRow("Relay address", address)
            }
            pcs.forEach { paired ->
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text(paired.name, style = TypeScale.bodyStrong)
                        Text("Paired PC", style = TypeScale.small, color = Duet.colors.textMuted)
                    }
                    DuetButton("Forget", ButtonStyle.Danger, true, compact = true, description = "Forget ${paired.name}") { forgetting = paired }
                }
            }
            if (pcs.isEmpty()) Text("No paired PC yet.", style = TypeScale.small, color = Duet.colors.textMuted)
        }
        Group("Notification") {
            Column {
                link.settings.declared(NOTIFICATION_BUTTON)?.let { SettingRow(it, values[it.id], true) { value -> link.settings.change(it.id, value) } }
                Text("Shown in Duet's notification.", style = TypeScale.small, color = Duet.colors.textMuted)
            }
        }
        Group("Permissions") {
            needs.all.forEach { need ->
                val granted = need !in needs.missing
                ItemRow(need.title, if (granted) null else need.why, badge = { if (granted) DuetIcon(DuetIcons.check, Modifier.semantics { contentDescription = "On" }, Duet.colors.textMuted, Size.iconSmall) else StatusBadge("Off", Duet.colors.warning) }) {
                    if (!granted) DuetButton(needs.label(need), ButtonStyle.Secondary, true, compact = true, description = "${needs.label(need)}: ${need.title}") { needs.answer(need) }
                }
            }
        }
        val extras = homes.flatMap(FeatureHome::extras)
        if (extras.isNotEmpty()) {
            Group("Hands-free extras") {
                Text("Optional. Set up once from Duet on your PC.", style = TypeScale.small, color = Duet.colors.textMuted)
                extras.forEach { extra ->
                    val (more, setMore) = rememberExpanded("extra.${extra.title}")
                    Expandable(
                        extra.title, more, { setMore(!more) },
                        badge = {
                            when (extra.state) {
                                ExtraState.On -> DuetIcon(DuetIcons.check, Modifier.semantics { contentDescription = "On" }, Duet.colors.textMuted, Size.iconSmall)
                                ExtraState.Off -> StatusBadge("Off", Duet.colors.textMuted)
                                ExtraState.Reset -> StatusBadge("Turned off", Duet.colors.warning)
                            }
                        },
                    ) {
                        if (extra.state == ExtraState.Reset && !status.away) Text("Turned off since setup. Duet on your PC can turn it back on.", style = TypeScale.small)
                        Text(extra.detail, style = TypeScale.small, color = Duet.colors.textMuted)
                        extra.action?.let { ActionButton(it, ButtonStyle.Secondary, compact = true) }
                    }
                }
            }
        }
        val extensions = homes.mapNotNull(FeatureHome::extension)
        if (extensions.isNotEmpty()) {
            Group("Extensions") {
                extensions.forEach { extension ->
                    Text(extension.title, style = TypeScale.headline)
                    Text(extension.warning, style = TypeScale.small, color = Duet.colors.warning)
                    extension.toggles.forEach { LocalToggleRow(it) }
                }
            }
        }
        Group("About") {
            if (status.away) ItemRow("Updates", NEEDS_LOCAL)
            else update?.let { UpdateRow(it) { open(ABOUT) } }
            NavRow("About Duet", null, icon = DuetIcons.info) { open(ABOUT) }
        }
    }

    forgetting?.let { paired ->
        ConfirmDialog("Forget ${paired.name}?", "Pair again to use it.", "Forget", { forgetting = null }) {
            link.forget(paired.id)
            forgetting = null
        }
    }
}

@Composable
private fun Group(title: String, content: @Composable ColumnScope.() -> Unit) {
    Column {
        SectionTitle(title)
        Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = Modifier.fillMaxWidth().animatedSize()) {
            Column(Modifier.padding(horizontal = Space.l, vertical = Space.m), verticalArrangement = Arrangement.spacedBy(Space.m), content = content)
        }
    }
}

@Composable
private fun LocalToggleRow(toggle: LocalToggle) {
    val checked by toggle.preference.state.collectAsState()
    ToggleRow(toggle.label, null, checked) { toggle.preference.set(it) }
}
