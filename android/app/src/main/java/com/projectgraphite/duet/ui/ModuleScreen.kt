package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.core.RouteKind
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.clipboard.CLIPBOARD_MODE
import com.projectgraphite.duet.feature.clipboard.MANUAL_CLIPBOARD_NOTE
import com.projectgraphite.duet.feature.clipboard.phoneToPcIsManual
import com.projectgraphite.duet.feature.control.BANKING_SAFE
import com.projectgraphite.duet.feature.grants.GrantsFeature
import com.projectgraphite.duet.feature.screen.SCREEN_METHOD
import com.projectgraphite.duet.feature.screen.SCREEN_METHOD_SCRCPY
import com.projectgraphite.duet.feature.screen.scrcpyUnavailableReason
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.ChoiceRow
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.EmptyState
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.toneColor
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull

@Composable
fun ModuleScreen(link: Link, resumeCount: Int, id: String, back: () -> Unit) {
    val homes by link.homes.collectAsState(emptyList())
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val advertised by link.settings.advertised.collectAsState()
    val route by link.connectedRoute.collectAsState()
    val context = LocalContext.current
    val grants by remember { context.feature<GrantsFeature>() }.grants.collectAsState()
    val index = link.features.indexOfFirst { it.module?.id == id }
    val feature = link.features.getOrNull(index)
    val home = homes.getOrNull(index)
    val card = home?.card
    val needs = rememberNeeds(link, resumeCount, homes)
    var settingsOpen by remember { mutableStateOf(false) }
    val module = feature?.module
    val needsLocal = status.away && card?.state == NEEDS_LOCAL
    val sheetSettings = feature?.settings.orEmpty().filterNot { id == "screen" && it.id == SCREEN_METHOD }
    val connected = status.state == LinkState.Connected
    PageScaffold(module?.title, back, header = {
        if (sheetSettings.isNotEmpty() && !needsLocal) IconAction(DuetIcons.settings, "${module?.title} settings") { settingsOpen = true }
    }) {
        if (module == null || card == null) {
            EmptyState(DuetIcons.link, "Not available right now", "This module is back once your PC is connected.")
            return@PageScaffold
        }
        val tone = toneColor(card.tone)
        Card {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                DuetIcon(module.icon, tint = tone)
                StatusText(card.actions.firstOrNull()?.unavailable ?: card.state, if (needsLocal) TypeScale.small else TypeScale.bodyStrong, if (needsLocal) Duet.colors.textMuted else tone, Modifier.weight(1f))
            }
            card.detail?.let { Text(it, style = TypeScale.body, color = Duet.colors.textMuted) }
            card.actions.filter { it.unavailable == null }.forEachIndexed { position, action ->
                ActionButton(action, if (position == 0) ButtonStyle.Primary else ButtonStyle.Secondary)
            }
        }
        if (id == "screen" && !needsLocal) {
            val onWifi = connected && route == RouteKind.WiFi
            val canUseScrcpy = onWifi && grants.secureSettings
            feature.settings.firstOrNull { it.id == SCREEN_METHOD && it.id in advertised }?.let { method ->
                Card {
                    SettingRow(method, values[SCREEN_METHOD], connected, scrcpyUnavailableReason(onWifi, grants.secureSettings), listOf(true, canUseScrcpy)) { link.settings.change(SCREEN_METHOD, it) }
                }
            }
            val usingScrcpy = SCREEN_METHOD in advertised && values[SCREEN_METHOD]?.contentOrNull == SCREEN_METHOD_SCRCPY
            val bankingSafe = values[BANKING_SAFE]?.booleanOrNull == true
            Card {
                Text("Control from this PC", style = TypeScale.bodyStrong)
                Text(
                    when {
                        usingScrcpy -> "scrcpy controls the phone without Duet control."
                        bankingSafe && !grants.secureSettings -> "Needs Hands-free extras while Safe for banking apps is on."
                        grants.accessibility || grants.secureSettings -> "Ready"
                        else -> "Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras."
                    },
                    style = TypeScale.body,
                    color = Duet.colors.textMuted,
                )
            }
        }
        val missing = home.needs.filter { it in needs.missing }
        if (!needsLocal && missing.isNotEmpty()) Section("Before you start", needs.hint(missing), missing.map { need -> { NeedRow(need.title, need.why, false, need.optional, needs.label(need)) { needs.answer(need) } } })
    }
    if (settingsOpen && sheetSettings.isNotEmpty() && !needsLocal) {
        Sheet("${module?.title} settings", { settingsOpen = false }) {
            if (!connected && sheetSettings.any { it.owner == Owner.Pc }) Text("Connect to your PC to change these.", style = TypeScale.small, color = Duet.colors.textMuted)
            sheetSettings.forEach { setting ->
                SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || connected, MANUAL_CLIPBOARD_NOTE.takeIf { setting.id == CLIPBOARD_MODE && values.phoneToPcIsManual() }) { link.settings.change(setting.id, it) }
            }
        }
    }
}

@Composable
fun SettingRow(setting: SharedSetting, value: JsonPrimitive?, enabled: Boolean, detail: String? = null, allowed: List<Boolean>? = null, change: (JsonPrimitive) -> Unit) {
    if (setting.choices.isEmpty()) {
        ToggleRow(setting.label, detail, value?.booleanOrNull == true, enabled) { change(JsonPrimitive(it)) }
    } else {
        ChoiceRow(setting.label, setting.choices.map { it.label }, setting.choices.indexOfFirst { it.value == value }, enabled, detail, allowed) { change(setting.choices[it].value) }
    }
}
