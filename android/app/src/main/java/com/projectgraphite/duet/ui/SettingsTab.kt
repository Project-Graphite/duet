package com.projectgraphite.duet.ui

import android.app.KeyguardManager
import android.content.Intent
import android.provider.Settings
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.DuetApp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ABOUT
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.core.BANKING_SAFE
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.OneTimeGrants
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.SHARING
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.link.NOTIFICATION_BUTTON
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.control.ControlFeature
import com.projectgraphite.duet.feature.pcscreen.PcScreenFeature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionRow
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.ChoiceRow
import com.projectgraphite.duet.ui.design.ConfirmDialog
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.Expandable
import com.projectgraphite.duet.ui.design.NavRow
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TwoColumns
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun SettingsTab(link: Link, resumeCount: Int, open: (String) -> Unit) {
    val status by link.status.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val pc by link.connectedPc.collectAsState()
    val chosen by link.selection.collectAsState()
    val appLock by link.preferences.appLock.state.collectAsState()
    val appearance by link.preferences.appearance.state.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val context = LocalContext.current
    val update by remember { context.feature<UpdatesFeature>() }.state.collectAsState()
    val needs = rememberNeeds(link, resumeCount, homes)
    val secure = remember(resumeCount) { context.getSystemService(KeyguardManager::class.java).isDeviceSecure }
    val shared = link.choices.filter { choice -> SHARED.any { it.choice == choice.id } }
    val name = pc?.name ?: pcs.singleOrNull()?.name ?: stringResource(R.string.ui_your_pc_title)
    var connection by rememberSaveable { mutableStateOf(false) }
    var forgetting by remember { mutableStateOf<PairedPc?>(null) }
    val appearanceLabels = listOf(stringResource(R.string.settings_appearance_system), stringResource(R.string.settings_appearance_light), stringResource(R.string.settings_appearance_dark))
    PageScaffold(stringResource(R.string.settings_title), null, wide = true) {
        TwoColumns(listOfNotNull<@Composable () -> Unit>(
            {
                CardRows(
                    listOf<@Composable () -> Unit>(
                        { ValueRow(stringResource(R.string.sharing_title), stringResource(R.string.settings_n_of_m_on, shared.count(chosen::includes), shared.size), DuetIcons.phone) { open(SHARING) } },
                        { ValueRow(stringResource(R.string.settings_permissions), if (needs.missing.none { !it.optional }) stringResource(R.string.settings_all_allowed) else pluralStringResource(R.plurals.settings_permissions_missing, needs.missing.count { !it.optional }, needs.missing.count { !it.optional }), DuetIcons.shield) { open(PERMISSIONS) } },
                    ),
                )
            },
            {
                Section(stringResource(R.string.settings_general), rows = listOf<@Composable () -> Unit>(
                    { ChoiceRow(stringResource(R.string.settings_appearance), appearanceLabels, appearance.ordinal, true) { link.preferences.appearance.set(Appearance.entries[it]) } },
                    {
                        ToggleRow(
                            stringResource(R.string.settings_lock_duet),
                            stringResource(if (secure) R.string.settings_lock_detail else R.string.settings_lock_needs_screen_lock),
                            appLock && secure, secure,
                        ) { (context.applicationContext as DuetApp).lock.set(it) }
                    },
                ) + homes.flatMap(FeatureHome::toggles).map { { LocalToggleRow(it) } })
            },
            {
                Section(stringResource(R.string.settings_connection), rows = buildList<@Composable () -> Unit> {
                    if (pcs.isEmpty()) add { Text(stringResource(R.string.settings_no_paired_pc), style = TypeScale.small, color = Duet.colors.textMuted) }
                    else add { ValueRow(name, status.label.asString(), DuetIcons.monitor) { connection = true } }
                    pcs.forEach { paired -> add { ActionRow(stringResource(R.string.settings_forget, paired.name), danger = true) { forgetting = paired } } }
                })
            },
            if (context.canOfferShortcuts()) { { ShortcutsSection() } } else null,
            { MoreOptions(link, homes, resumeCount, open) },
            {
                Section(stringResource(R.string.about_title), rows = listOfNotNull<@Composable () -> Unit>(
                    if (status.away) null else update?.let { { UpdateRow(it) { open(ABOUT) } } },
                    { NavRow(stringResource(R.string.settings_about_duet), BuildConfig.VERSION_NAME) { open(ABOUT) } },
                ))
            },
        ))
    }
    if (connection) ConnectionSheet(link, name, resumeCount) { connection = false }
    forgetting?.let { paired ->
        ConfirmDialog(stringResource(R.string.settings_forget_title, paired.name), stringResource(R.string.settings_forget_detail), stringResource(R.string.settings_forget_confirm), { forgetting = null }) {
            link.forget(paired.id)
            forgetting = null
        }
    }
}

@Composable
private fun MoreOptions(link: Link, homes: List<FeatureHome>, resumeCount: Int, open: (String) -> Unit) {
    val context = LocalContext.current
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val chosen by link.selection.collectAsState()
    val stayAvailable by link.preferences.stayAvailable.state.collectAsState()
    val extras = homes.flatMap(FeatureHome::extras)
    val connected = status.state == LinkState.Connected
    val resolver = context.contentResolver
    val screen = remember { context.feature<PcScreenFeature>() }
    val usbFailed = stringResource(R.string.settings_usb_failed)
    var usbDebugging by remember(resumeCount) { mutableStateOf(Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) != 0) }
    var expanded by rememberSaveable { mutableStateOf(false) }
    var tuning by rememberSaveable { mutableStateOf(false) }
    CardRows(listOf {
        Expandable(stringResource(R.string.ui_more_options), expanded, { expanded = !expanded }) {
            CardRows(buildList<@Composable () -> Unit> {
                add { ToggleRow(stringResource(R.string.settings_stay_available), stringResource(R.string.settings_stay_available_detail), stayAvailable) { link.preferences.stayAvailable.set(it) } }
                link.settings.declared("link.stopOnLock")?.let { add { SettingRow(it, values[it.id], connected, stringResource(R.string.settings_connect_to_change).takeIf { !connected }) { value -> link.settings.change(it.id, value) } } }
                link.settings.declared(NOTIFICATION_BUTTON)
                    ?.let { button -> SharedSetting(button.id, button.label, button.owner, button.default, button.choices.filter { option -> link.choices.none { it.id == option.value.content && !chosen.includes(it) } }) }
                    ?.takeIf { it.choices.size > 1 }
                    ?.let { add { SettingRow(it, values[it.id], true, stringResource(R.string.settings_shown_in_notification)) { value -> link.settings.change(it.id, value) } } }
                if (chosen.includes(link.choiceOf(screen))) add { NavRow(stringResource(R.string.settings_pc_screen_picture), null) { tuning = true } }
                link.settings.declared(BANKING_SAFE)?.let { setting ->
                    add {
                        SettingRow(setting, values[BANKING_SAFE], true, stringResource(R.string.settings_banking_detail)) {
                            link.settings.change(BANKING_SAFE, it)
                            context.feature<ControlFeature>().refresh()
                        }
                    }
                }
                if (extras.isNotEmpty()) add { ValueRow(stringResource(R.string.settings_hands_free), if (extras.all { it.state == ExtraState.On }) stringResource(R.string.settings_all_on) else stringResource(R.string.settings_n_of_m_on, extras.count { it.state == ExtraState.On }, extras.size)) { open(HANDS_FREE) } }
                if (usbDebugging) add {
                    NeedRow(stringResource(R.string.settings_usb_on), stringResource(R.string.settings_usb_why), false, false, stringResource(if (OneTimeGrants.secureSettings(context)) R.string.settings_turn_off else R.string.settings_developer_options)) {
                        if (OneTimeGrants.secureSettings(context)) {
                            Settings.Global.putInt(resolver, Settings.Global.ADB_ENABLED, 0)
                            usbDebugging = Settings.Global.getInt(resolver, Settings.Global.ADB_ENABLED, 0) != 0
                            if (usbDebugging) link.feedback(usbFailed)
                        } else {
                            context.startActivity(Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS))
                        }
                    }
                }
            }, plain = true)
        }
    })
    if (tuning) Sheet(stringResource(R.string.settings_pc_screen_picture), { tuning = false }) {
        CardRows(screen.settings.map { setting -> { SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || connected) { link.settings.change(setting.id, it) } } }, plain = true)
    }
}

@Composable
private fun LocalToggleRow(toggle: LocalToggle) {
    val checked by toggle.preference.state.collectAsState()
    ToggleRow(toggle.label, toggle.detail, checked) { toggle.preference.set(it) }
}
