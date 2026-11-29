package com.projectgraphite.duet.ui

import android.content.Intent
import android.provider.Settings
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import com.projectgraphite.duet.core.NEEDS_LOCAL
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.padding
import androidx.compose.ui.Modifier
import com.projectgraphite.duet.ui.design.Space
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
import com.projectgraphite.duet.core.OneTimeGrants
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.link.AwayChoice
import com.projectgraphite.duet.core.link.relayAddress
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.link.NOTIFICATION_BUTTON
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.clipboard.MANUAL_CLIPBOARD_NOTE
import com.projectgraphite.duet.feature.clipboard.phoneToPcIsManual
import com.projectgraphite.duet.feature.control.BANKING_SAFE
import com.projectgraphite.duet.feature.control.ControlFeature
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
    val awayChoices by link.away.all.collectAsState()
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
            pcs.forEach { paired ->
                val choice = awayChoices[paired.id] ?: AwayChoice()
                val valid = relayAddress(choice.relayUrl, BuildConfig.DEBUG) != null
                val detail = when {
                    choice.relayUrl.isEmpty() -> "No relay address yet. Set it in Duet on your PC."
                    !valid -> "Invalid relay address."
                    else -> "Stay connected over the internet when the phone and PC are on different networks."
                }
                add { ToggleRow("Away mode for ${paired.name}", detail, choice.on, valid || choice.on) { link.setAway(paired.id, it) } }
                if (valid) {
                    add {
                        Column {
                            Text("Relay address", style = TypeScale.bodyStrong)
                            Text(choice.relayUrl, style = TypeScale.small, color = Duet.colors.textMuted)
                        }
                    }
                }
            }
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
        val resolver = context.contentResolver
        var usbDebugging by remember(resumeCount) { mutableStateOf(Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) != 0) }
        link.settings.declared(BANKING_SAFE)?.let { setting ->
            Section("Banking apps", rows = buildList<@Composable () -> Unit> {
                add {
                    SettingRow(setting, values[BANKING_SAFE], true, "Keeps Duet's accessibility service off unless your PC is controlling this phone. For apps like InstaPay.") {
                        link.settings.change(BANKING_SAFE, it)
                        context.feature<ControlFeature>().refresh()
                    }
                }
                if (usbDebugging) {
                    val granted = OneTimeGrants.secureSettings(context)
                    add {
                        NeedRow("USB debugging is on", "Some banking apps refuse it.", false, false, if (granted) "Turn off" else "Developer options") {
                            if (OneTimeGrants.secureSettings(context)) {
                                Settings.Global.putInt(resolver, Settings.Global.ADB_ENABLED, 0)
                                usbDebugging = Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) != 0
                                if (usbDebugging) link.feedback("Couldn't turn off USB debugging.")
                            } else {
                                context.startActivity(Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS))
                            }
                        }
                    }
                }
                if (values.phoneToPcIsManual()) add { Text(MANUAL_CLIPBOARD_NOTE, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(vertical = Space.xs)) }
            })
        }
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
                        if (extra.state == ExtraState.Reset && !status.away) Text("Turned off since setup. Duet on your PC can turn it back on.", style = TypeScale.small)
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
            if (status.away) {
                {
                    Column {
                        Text("Updates", style = TypeScale.bodyStrong)
                        Text(NEEDS_LOCAL, style = TypeScale.small, color = Duet.colors.textMuted)
                    }
                }
            } else update?.let { { UpdateRow(it) { open(ABOUT) } } },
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
