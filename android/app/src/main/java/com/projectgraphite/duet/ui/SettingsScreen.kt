package com.projectgraphite.duet.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Surface
import androidx.compose.ui.unit.dp
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.window.Dialog
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull

@Composable
fun SettingsScreen(link: Link, resumeCount: Int, open: (String) -> Unit, back: () -> Unit) {
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val stayAvailable by link.preferences.stayAvailable.state.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val context = LocalContext.current
    val update by remember { context.feature<UpdatesFeature>() }.state.collectAsState()
    val needs = rememberNeeds(link, resumeCount, homes)
    val connected = status.state == LinkState.Connected
    var forgetting by remember { mutableStateOf<PairedPc?>(null) }
    val groups = buildList {
        link.features.forEachIndexed { index, feature ->
            if (feature.settings.isNotEmpty()) add((homes.getOrNull(index)?.card?.title ?: "") to feature.settings)
        }
    }

    PageScaffold("Settings", back) {
        groups.forEach { (title, settings) ->
            Section(title) {
                if (!connected && settings.any { it.owner == Owner.Pc }) Text("Connect to your PC to change these.", style = Graphite.Small, color = Graphite.Muted)
                settings.forEach { SettingRow(it, values[it.id], it.owner == Owner.Phone || connected) { value -> link.settings.change(it.id, value) } }
            }
        }
        Section("Connection") {
            ToggleRow("Stay available", null, stayAvailable) { link.preferences.stayAvailable.set(it) }
            link.settings.declared("link.stopOnLock")?.let { SettingRow(it, values[it.id], connected) { value -> link.settings.change(it.id, value) } }
            Text("Paired PCs", style = Graphite.H3)
            if (pcs.isEmpty()) Text("None yet", style = Graphite.Small, color = Graphite.Muted)
            pcs.forEach { paired ->
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(paired.name, style = Graphite.Body, modifier = Modifier.weight(1f))
                    GraphiteButton("Forget", ButtonStyle.Danger, true, compact = true, description = "Forget ${paired.name}") { forgetting = paired }
                }
            }
        }
        Section("Permissions") {
            needs.all.forEach { need ->
                val granted = need !in needs.missing
                ItemRow(need.title, if (granted) null else need.why, badge = { StatusBadge(if (granted) "On" else "Off", if (granted) Graphite.Live else Graphite.Muted) }) {
                    if (!granted) GraphiteButton(needs.label(need), ButtonStyle.Secondary, true, compact = true, description = "${needs.label(need)}: ${need.title}") { needs.answer(need) }
                }
            }
        }
        val extras = homes.flatMap(FeatureHome::extras)
        if (extras.isNotEmpty()) {
            Section("Hands-free extras") {
                Text("Optional. Set up once from Duet on your PC.", style = Graphite.Small, color = Graphite.Muted)
                extras.forEach { extra ->
                    var more by remember(extra.title) { mutableStateOf(false) }
                    ItemRow(
                        extra.title, null,
                        badge = {
                            when (extra.state) {
                                ExtraState.On -> StatusBadge("On", Graphite.Live)
                                ExtraState.Off -> StatusBadge("Off", Graphite.Muted)
                                ExtraState.Reset -> StatusBadge("Turned off", Graphite.Wip)
                            }
                        },
                    ) {
                        if (extra.state == ExtraState.Reset) Text("Turned off since setup. Duet on your PC can turn it back on.", style = Graphite.Small)
                        Expander("More", more) { more = !more }
                        if (more) {
                            Text(extra.detail, style = Graphite.Small, color = Graphite.Muted)
                            extra.action?.let { ActionButton(it, ButtonStyle.Secondary, compact = true) }
                        }
                    }
                }
            }
        }
        val extensions = homes.mapNotNull(FeatureHome::extension)
        if (extensions.isNotEmpty()) {
            Section("Extensions") {
                extensions.forEach { extension ->
                    Text(extension.title, style = Graphite.H3)
                    Text(extension.warning, style = Graphite.Small, color = Graphite.Wip)
                    extension.toggles.forEach { LocalToggleRow(it) }
                }
            }
        }
        Section("About") {
            update?.let { UpdateRow(it) { open(ABOUT) } }
            NavRow("Licences, privacy and terms", null) { open(ABOUT) }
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
private fun Section(title: String, content: @Composable () -> Unit) {
    val (expanded, setExpanded) = rememberExpanded(title)
    Surface(color = Graphite.Surface, shape = Graphite.CardShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(horizontal = Graphite.Space6, vertical = Graphite.Space2), verticalArrangement = Arrangement.spacedBy(Graphite.Space3)) {
            NavRow(title, null, if (expanded) "⌃" else "⌄", if (expanded) "Expanded" else "Collapsed") { setExpanded(!expanded) }
            if (expanded) {
                content()
                Spacer(Modifier.height(Graphite.Space2))
            }
        }
    }
}

@Composable
private fun SettingRow(setting: SharedSetting, value: JsonPrimitive?, enabled: Boolean, change: (JsonPrimitive) -> Unit) {
    if (setting.choices.isEmpty()) {
        ToggleRow(setting.label, null, value?.booleanOrNull == true, enabled) { change(JsonPrimitive(it)) }
    } else {
        ChoiceRow(setting.label, setting.choices.map { it.label }, setting.choices.indexOfFirst { it.value == value }, enabled) { change(setting.choices[it].value) }
    }
}

@Composable
private fun LocalToggleRow(toggle: LocalToggle) {
    val checked by toggle.preference.state.collectAsState()
    ToggleRow(toggle.label, null, checked) { toggle.preference.set(it) }
}

@Composable
fun ConfirmDialog(title: String, detail: String, confirm: String, dismiss: () -> Unit, accept: () -> Unit) {
    Dialog(onDismissRequest = dismiss) {
        Card {
            Text(title, style = Graphite.H2, fontWeight = FontWeight.SemiBold)
            Text(detail, style = Graphite.Small, color = Graphite.Muted)
            Row(horizontalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                GraphiteButton("Cancel", ButtonStyle.Secondary, true, Modifier.weight(1f), onClick = dismiss)
                GraphiteButton(confirm, ButtonStyle.Primary, true, Modifier.weight(1f), onClick = accept)
            }
        }
    }
}
