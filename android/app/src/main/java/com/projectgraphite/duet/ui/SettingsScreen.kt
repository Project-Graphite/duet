package com.projectgraphite.duet.ui

import android.app.KeyguardManager
import android.content.Intent
import android.os.Build
import android.provider.Settings
import android.text.format.Formatter
import com.projectgraphite.duet.DuetApp
import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.R
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.padding
import androidx.compose.ui.Modifier
import com.projectgraphite.duet.ui.design.Space
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.OneTimeGrants
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.link.AwayChoice
import com.projectgraphite.duet.core.mobileBytesThisMonth
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.link.NOTIFICATION_BUTTON
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.beacon.BeaconFeature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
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
import com.projectgraphite.duet.ui.design.StatusLine
import com.projectgraphite.duet.ui.design.TwoColumns
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

@Composable
fun SettingsScreen(link: Link, resumeCount: Int, open: (String) -> Unit) {
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val stayAvailable by link.preferences.stayAvailable.state.collectAsState()
    val appLock by link.preferences.appLock.state.collectAsState()
    val appearance by link.preferences.appearance.state.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val context = LocalContext.current
    val update by remember { context.feature<UpdatesFeature>() }.state.collectAsState()
    val agents = remember { context.feature<BeaconFeature>() }
    val agentsOffered by agents.offered.state.collectAsState()
    val needs = rememberNeeds(link, resumeCount, homes)
    val connected = status.state == LinkState.Connected
    val awayChoices by link.away.all.collectAsState()
    val awayOnMetered by link.preferences.awayOnMetered.state.collectAsState()
    val saveMobileData by link.preferences.saveMobileData.state.collectAsState()
    val mobileUsed by produceState<Long?>(null, resumeCount) {
        value = if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) null else withContext(Dispatchers.IO) { mobileBytesThisMonth(context) }
    }
    var forgetting by remember { mutableStateOf<PairedPc?>(null) }
    val chosen by link.selection.collectAsState()

    val usbFailed = stringResource(R.string.settings_usb_failed)
    val appearanceLabels = listOf(stringResource(R.string.settings_appearance_system), stringResource(R.string.settings_appearance_light), stringResource(R.string.settings_appearance_dark))
    PageScaffold(stringResource(R.string.settings_title), null, wide = true) {
        val missing = needs.all.filter { it in needs.missing }
        val allowed = needs.all - missing.toSet()
        val resolver = context.contentResolver
        var usbDebugging by remember(resumeCount) { mutableStateOf(Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) != 0) }
        val secure = remember(resumeCount) { context.getSystemService(KeyguardManager::class.java).isDeviceSecure }
        val extras = homes.flatMap(FeatureHome::extras)
        TwoColumns(listOfNotNull<@Composable () -> Unit>(
        {
        Section(stringResource(R.string.settings_general), rows = listOfNotNull<@Composable () -> Unit>(
            { ChoiceRow(stringResource(R.string.settings_appearance), appearanceLabels, appearance.ordinal, true) { link.preferences.appearance.set(Appearance.entries[it]) } },
            link.settings.declared(NOTIFICATION_BUTTON)
                ?.let { button -> SharedSetting(button.id, button.label, button.owner, button.default, button.choices.filter { option -> link.choices.none { it.id == option.value.content && !chosen.includes(it) } }) }
                ?.takeIf { it.choices.size > 1 }
                ?.let { { SettingRow(it, values[it.id], true, stringResource(R.string.settings_shown_in_notification)) { value -> link.settings.change(it.id, value) } } },
        ))
        },
        {
        Section(stringResource(R.string.settings_connection), rows = buildList<@Composable () -> Unit> {
            pcs.forEach { paired ->
                add {
                    Column {
                        Text(paired.name, style = TypeScale.bodyStrong)
                        Text(stringResource(R.string.settings_paired_pc), style = TypeScale.small, color = Duet.colors.textMuted)
                    }
                }
            }
            if (pcs.isEmpty()) add { Text(stringResource(R.string.settings_no_paired_pc), style = TypeScale.small, color = Duet.colors.textMuted) }
            add { ToggleRow(stringResource(R.string.settings_stay_available), stringResource(R.string.settings_stay_available_detail), stayAvailable) { link.preferences.stayAvailable.set(it) } }
            link.settings.declared("link.stopOnLock")?.let { add { SettingRow(it, values[it.id], connected, stringResource(R.string.settings_connect_to_change).takeIf { !connected }) { value -> link.settings.change(it.id, value) } } }
            pcs.forEach { paired ->
                val choice = awayChoices[paired.id] ?: AwayChoice()
                add {
                    ToggleRow(
                        if (pcs.size == 1) stringResource(R.string.settings_away_mode) else stringResource(R.string.settings_away_mode_for, paired.name),
                        if (choice.on) choice.relay?.let { stringResource(R.string.settings_away_relay_detail, it.host) } ?: stringResource(R.string.settings_away_on_detail) else stringResource(R.string.settings_away_off_detail),
                        choice.dials,
                        choice.on,
                    ) { link.setAway(paired.id, it) }
                }
            }
            if (pcs.isNotEmpty()) {
                add {
                    ToggleRow(
                        stringResource(R.string.settings_away_mobile),
                        stringResource(R.string.settings_away_mobile_detail),
                        awayOnMetered,
                        pcs.any { awayChoices[it.id]?.on == true },
                    ) { link.preferences.awayOnMetered.set(it) }
                }
                add {
                    ToggleRow(
                        stringResource(R.string.settings_save_mobile),
                        listOfNotNull(
                            stringResource(R.string.settings_save_mobile_detail),
                            mobileUsed?.let { stringResource(R.string.settings_save_mobile_used, Formatter.formatShortFileSize(context, it)) },
                        ).joinToString("\n"),
                        saveMobileData,
                    ) { link.preferences.saveMobileData.set(it) }
                }
            }
            pcs.forEach { paired -> add { ActionRow(stringResource(R.string.settings_forget, paired.name), danger = true) { forgetting = paired } } }
        })
        },
        {
        Section(stringResource(R.string.settings_security), rows = buildList<@Composable () -> Unit> {
            add {
                ToggleRow(
                    stringResource(R.string.settings_lock_duet),
                    stringResource(if (secure) R.string.settings_lock_detail else R.string.settings_lock_needs_screen_lock),
                    appLock && secure, secure,
                ) { (context.applicationContext as DuetApp).lock.set(it) }
            }
            link.settings.declared(BANKING_SAFE)?.let { setting ->
                add {
                    SettingRow(setting, values[BANKING_SAFE], true, stringResource(R.string.settings_banking_detail)) {
                        link.settings.change(BANKING_SAFE, it)
                        context.feature<ControlFeature>().refresh()
                    }
                }
            }
            if (usbDebugging) {
                val granted = OneTimeGrants.secureSettings(context)
                add {
                    NeedRow(stringResource(R.string.settings_usb_on), stringResource(R.string.settings_usb_why), false, false, stringResource(if (granted) R.string.settings_turn_off else R.string.settings_developer_options)) {
                        if (OneTimeGrants.secureSettings(context)) {
                            Settings.Global.putInt(resolver, Settings.Global.ADB_ENABLED, 0)
                            usbDebugging = Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) != 0
                            if (usbDebugging) link.feedback(usbFailed)
                        } else {
                            context.startActivity(Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS))
                        }
                    }
                }
            }
            if (values.phoneToPcIsManual() && link.included(context.feature<ClipboardFeature>())) add { Text(stringResource(R.string.clipboard_manual_note), style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(vertical = Space.xs)) }
            add { ValueRow(stringResource(R.string.settings_permissions), if (missing.isEmpty()) stringResource(R.string.settings_all_allowed) else pluralStringResource(R.plurals.settings_permissions_summary, missing.size, missing.size, allowed.size)) { open(PERMISSIONS) } }
            if (extras.isNotEmpty()) add { ValueRow(stringResource(R.string.settings_hands_free), if (extras.all { it.state == ExtraState.On }) stringResource(R.string.settings_all_on) else stringResource(R.string.settings_n_of_m_on, extras.count { it.state == ExtraState.On }, extras.size)) { open(HANDS_FREE) } }
        })
        },
        {
        Section(stringResource(R.string.home_features), rows = buildList<@Composable () -> Unit> {
            add { ToggleRow(stringResource(R.string.settings_only_selected), stringResource(R.string.settings_only_selected_detail), chosen.only) { link.limit(it) } }
            if (chosen.only) link.choices.filter { agentsOffered || it !== link.choiceOf(agents) }.forEach { choice -> add { ToggleRow(stringResource(choice.title), null, choice.id in chosen.selected) { link.select(choice, it) } } }
        })
        },
        ) + homes.mapNotNull(FeatureHome::extension).map { extension ->
            { Section(stringResource(R.string.settings_extensions), extension.warning, listOf<@Composable () -> Unit>({ Text(extension.title, style = TypeScale.bodyStrong) }) + extension.toggles.map { { LocalToggleRow(it) } }) }
        } + listOf<@Composable () -> Unit>({
        Section(stringResource(R.string.about_title), rows = listOfNotNull<@Composable () -> Unit>(
            if (status.away) {
                {
                    Column {
                        Text(stringResource(R.string.settings_updates), style = TypeScale.bodyStrong)
                        Text(stringResource(R.string.needs_local), style = TypeScale.small, color = Duet.colors.textMuted)
                    }
                }
            } else update?.let { { UpdateRow(it) { open(ABOUT) } } },
            { NavRow(stringResource(R.string.settings_about_duet), null) { open(ABOUT) } },
        ))
        }))
    }

    forgetting?.let { paired ->
        ConfirmDialog(stringResource(R.string.settings_forget_title, paired.name), stringResource(R.string.settings_forget_detail), stringResource(R.string.settings_forget_confirm), { forgetting = null }) {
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
