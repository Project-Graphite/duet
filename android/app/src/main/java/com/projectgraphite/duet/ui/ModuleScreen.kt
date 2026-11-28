package com.projectgraphite.duet.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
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
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.ChoiceRow
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.EmptyState
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.SectionTitle
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusBadge
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.toneColor
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull

@Composable
fun ModuleScreen(link: Link, resumeCount: Int, id: String, back: () -> Unit) {
    val homes by link.homes.collectAsState(emptyList())
    val status by link.status.collectAsState()
    val index = link.features.indexOfFirst { it.module?.id == id }
    val feature = link.features.getOrNull(index)
    val home = homes.getOrNull(index)
    val card = home?.card
    val needs = rememberNeeds(link, resumeCount, homes)
    var settingsOpen by remember { mutableStateOf(false) }
    val module = feature?.module
    PageScaffold(module?.title, back, header = {
        if (feature != null && feature.settings.isNotEmpty()) IconAction(DuetIcons.settings, "${module?.title} settings") { settingsOpen = true }
    }) {
        if (module == null || card == null) {
            EmptyState(DuetIcons.link, "Not available right now", "This module is back once your PC is connected.")
            return@PageScaffold
        }
        val live = card.tone == Tone.Live
        Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = Modifier.fillMaxWidth()) {
            Column(Modifier.padding(Space.xl), verticalArrangement = Arrangement.spacedBy(Space.m)) {
                Box(Modifier.size(56.dp).background(if (live) Duet.colors.accentSoft else Duet.colors.surfaceRaised, CircleShape), contentAlignment = Alignment.Center) {
                    DuetIcon(module.icon, tint = if (live) Duet.colors.accent else Duet.colors.text, size = 28.dp)
                }
                StatusBadge(card.state, toneColor(card.tone))
                card.detail?.let { Text(it, style = TypeScale.body, color = Duet.colors.textMuted) }
                Spacer(Modifier.height(Space.xs))
                card.actions.forEachIndexed { position, action ->
                    ActionButton(action, if (position == 0) ButtonStyle.Primary else ButtonStyle.Secondary)
                }
            }
        }
        val missing = home.needs.filter { it in needs.missing }
        if (missing.isNotEmpty()) {
            Column {
                SectionTitle("Before you start")
                Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = Modifier.fillMaxWidth()) {
                    Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.l)) {
                        missing.forEach { need -> NeedRow(need.title, need.why, need.optional, needs.deniedNote(need), needs.label(need)) { needs.answer(need) } }
                    }
                }
            }
        }
    }
    if (settingsOpen && feature != null) {
        val values by link.settings.values.collectAsState()
        val connected = status.state == LinkState.Connected
        Sheet("${module?.title} settings", { settingsOpen = false }) {
            if (!connected && feature.settings.any { it.owner == Owner.Pc }) Text("Connect to your PC to change these.", style = TypeScale.small, color = Duet.colors.textMuted)
            feature.settings.forEach { setting -> SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || connected) { link.settings.change(setting.id, it) } }
        }
    }
}

@Composable
fun SettingRow(setting: SharedSetting, value: JsonPrimitive?, enabled: Boolean, change: (JsonPrimitive) -> Unit) {
    if (setting.choices.isEmpty()) {
        ToggleRow(setting.label, null, value?.booleanOrNull == true, enabled) { change(JsonPrimitive(it)) }
    } else {
        ChoiceRow(setting.label, setting.choices.map { it.label }, setting.choices.indexOfFirst { it.value == value }, enabled) { change(setting.choices[it].value) }
    }
}
