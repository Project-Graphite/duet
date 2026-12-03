package com.projectgraphite.duet.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.width
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.SliderState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import com.projectgraphite.duet.core.AWAY_CAPPED_NOTE
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.audio.AUDIO_OVER
import com.projectgraphite.duet.feature.audio.AUDIO_OVER_SCRCPY
import com.projectgraphite.duet.feature.audio.SILENCE_PHONE_AUDIO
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
import com.projectgraphite.duet.ui.design.Beside
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Chevron
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.tapRow
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.SectionTitle
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusLine
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.ChoiceRow
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.toneColor
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.intOrNull
import kotlin.math.roundToInt

class FeatureEntry(val id: String, val title: String, val icon: ImageVector, val modules: List<String>, val pushed: Boolean = false)

val FEATURES = listOf(
    FeatureEntry("screen", "Phone screen", DuetIcons.screen, listOf("screen"), pushed = true),
    FeatureEntry("audio", "Phone audio", DuetIcons.speaker, listOf("audio")),
    FeatureEntry("camera", "Camera", DuetIcons.camera, listOf("camera")),
    FeatureEntry("clipboard", "Clipboard", DuetIcons.clipboard, listOf("clipboard")),
    FeatureEntry("notifications", "Notifications", DuetIcons.bell, listOf("notifications")),
    FeatureEntry("dnd", "Do Not Disturb", DuetIcons.moon, listOf("dnd")),
    FeatureEntry("data", "Phone data", DuetIcons.phone, listOf("photos", "messages", "calls", "storage"), pushed = true),
)

private class ModuleHome(val id: String, val title: String, val home: FeatureHome) {
    val card: FeatureCard? get() = home.card
}

fun Link.offers(entry: FeatureEntry) = features.any { it.module?.id in entry.modules && included(it) }

private fun Link.modules(homes: List<FeatureHome>, ids: List<String>) = ids.mapNotNull { id ->
    val index = features.indexOfFirst { it.module?.id == id && included(it) }
    val home = homes.getOrNull(index)
    features.getOrNull(index)?.module?.let { module -> home?.let { ModuleHome(id, module.title, it) } }
}

private fun Link.settingsOf(id: String): List<SharedSetting> = features.first { it.module?.id == id }.settings

@Composable
fun FeatureList(link: Link, homes: List<FeatureHome>, needs: Needs, open: (FeatureEntry) -> Unit) {
    Column {
        SectionTitle("Features")
        CardRows(FEATURES.filter(link::offers).map { entry ->
            {
                val modules = link.modules(homes, entry.modules)
                val value = if (entry.id == "data") {
                    modules.sumOf { module -> module.home.needs.count { it in needs.missing && !it.optional } }.let { if (it > 0) "$it need access" else "Allowed" }
                } else {
                    modules.firstOrNull()?.card?.state
                }
                ValueRow(entry.title, value, entry.icon) { open(entry) }
            }
        })
    }
}

@Composable
fun ValueRow(title: String, value: String?, icon: ImageVector? = null, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(role = Role.Button, onClick = onClick)), verticalAlignment = Alignment.CenterVertically) {
        icon?.let {
            DuetIcon(it, tint = Duet.colors.textMuted)
            Spacer(Modifier.width(Space.m))
        }
        Beside(Modifier.weight(1f), start = { Text(title, style = TypeScale.bodyStrong) }) {
            value?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.End) }
        }
        Spacer(Modifier.width(Space.s))
        Chevron(-90f)
    }
}

@Composable
fun FeatureScreen(link: Link, resumeCount: Int, id: String, back: () -> Unit) {
    val homes by link.homes.collectAsState(emptyList())
    val entry = FEATURES.firstOrNull { it.id == id }
    PageScaffold(entry?.title, back) {
        if (entry != null) FeatureBody(link, homes, rememberNeeds(link, resumeCount, homes), entry)
    }
}

@Composable
fun ColumnScope.FeatureBody(link: Link, homes: List<FeatureHome>, needs: Needs, entry: FeatureEntry, plain: Boolean = false) {
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val route by link.connectedRoute.collectAsState()
    val modules = link.modules(homes, entry.modules)
    val connected = status.state == LinkState.Connected
    if (entry.id == "data") {
        CardRows(modules.map { module ->
            {
                val missing = module.home.needs.firstOrNull { it in needs.missing && !it.optional }
                DataRow(module, missing, needs)
            }
        })
        return
    }
    val module = modules.firstOrNull() ?: return
    val card = module.card
    card?.let { StatusCard(it, entry.icon, plain) }
    if (status.away && (entry.id == "screen" || entry.id == "camera")) Text(AWAY_CAPPED_NOTE, style = TypeScale.small, color = Duet.colors.textMuted)
    val advertised by link.settings.advertised.collectAsState()
    val audioUsesScrcpy = values[AUDIO_OVER]?.contentOrNull == AUDIO_OVER_SCRCPY
    val settings = link.settingsOf(module.id).filter {
        (it.range == null || it.id in advertised) && (it.id != SILENCE_PHONE_AUDIO || !audioUsesScrcpy)
    }
    val rows = buildList<@Composable () -> Unit> {
        if (entry.id == "screen") {
            val onWifi = connected && route == RouteKind.WiFi
            val hands = LocalContext.current.feature<GrantsFeature>().grants.value
            settings.firstOrNull { it.id == SCREEN_METHOD }?.let { method ->
                add { SettingRow(method, values[SCREEN_METHOD], connected, scrcpyUnavailableReason(onWifi, hands.secureSettings), listOf(true, onWifi && hands.secureSettings)) { link.settings.change(SCREEN_METHOD, it) } }
            }
            val usingScrcpy = values[SCREEN_METHOD]?.contentOrNull == SCREEN_METHOD_SCRCPY
            val bankingSafe = values[BANKING_SAFE]?.booleanOrNull == true
            add {
                Column {
                    Text("Control from this PC", style = TypeScale.bodyStrong)
                    Text(
                        when {
                            usingScrcpy -> "scrcpy controls the phone without Duet control."
                            bankingSafe && !hands.secureSettings -> "Needs Hands-free extras while Safe for banking apps is on."
                            hands.accessibility || hands.secureSettings -> "Ready"
                            else -> "Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras."
                        },
                        style = TypeScale.small,
                        color = Duet.colors.textMuted,
                    )
                }
            }
        }
        settings.filter { it.id != SCREEN_METHOD }.forEach { setting ->
            add {
                val detail = when (setting.id) {
                    AUDIO_OVER -> if (audioUsesScrcpy) "Plays without screen sharing. Set up Hands-free extras once over USB." else null
                    CLIPBOARD_MODE -> MANUAL_CLIPBOARD_NOTE.takeIf { values.phoneToPcIsManual() }
                    else -> null
                }
                SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || connected, detail) { link.settings.change(setting.id, it) }
            }
        }
    }
    if (rows.isNotEmpty()) {
        if (!connected && settings.any { it.owner == Owner.Pc }) Text("Connect to your PC to change these.", style = TypeScale.small, color = Duet.colors.textMuted)
        CardRows(rows, plain)
    }
    val missing = module.home.needs.filter { it in needs.missing }
    if (missing.isNotEmpty()) Section("Before you start", needs.hint(missing), missing.map { need -> { NeedRow(need.title, need.why, false, need.optional, needs.label(need)) { needs.answer(need) } } }, plain)
}

@Composable
private fun StatusCard(card: FeatureCard, icon: ImageVector, plain: Boolean) {
    val tone = toneColor(card.tone)
    val content: @Composable ColumnScope.() -> Unit = {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
            DuetIcon(icon, tint = tone)
            StatusText(card.actions.firstOrNull()?.unavailable ?: card.state, TypeScale.bodyStrong, tone, Modifier.weight(1f))
        }
        card.detail?.let { Text(it, style = TypeScale.body, color = Duet.colors.textMuted) }
        card.actions.filter { it.unavailable == null }.forEachIndexed { position, action ->
            ActionButton(action, if (position == 0) ButtonStyle.Primary else ButtonStyle.Secondary)
        }
    }
    if (plain) Column(verticalArrangement = Arrangement.spacedBy(Space.m), content = content) else Card(content = content)
}

@Composable
private fun DataRow(module: ModuleHome, missing: Need?, needs: Needs) {
    Column(Modifier.padding(vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Text(module.title, style = TypeScale.bodyStrong)
        if (missing == null) {
            module.card?.let { StatusLine(it.state, toneColor(it.tone)) }
        } else {
            Text(missing.why, style = TypeScale.small, color = Duet.colors.textMuted)
            DuetButton(needs.label(missing), ButtonStyle.Secondary, true, compact = true, description = "${needs.label(missing)}: ${module.title}") { needs.answer(missing) }
        }
    }
}

@Composable
fun SettingRow(setting: SharedSetting, value: JsonPrimitive?, enabled: Boolean, detail: String? = null, allowed: List<Boolean>? = null, change: (JsonPrimitive) -> Unit) {
    val range = setting.range
    if (range != null) {
        val slider = remember(value, enabled, range) {
            SliderState(
                value = (value?.intOrNull ?: setting.default.intOrNull ?: range.first).toFloat(),
                trackRange = range.first.toFloat()..range.last.toFloat(),
            )
        }
        Column {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(setting.label, style = TypeScale.bodyStrong)
                Text("${slider.value.roundToInt()}%", style = TypeScale.small, color = Duet.colors.textMuted)
            }
            Slider(
                state = slider,
                onValueChange = { slider.value = it },
                onValueChangeFinished = { change(JsonPrimitive(slider.value.roundToInt())) },
                enabled = enabled,
                colors = SliderDefaults.colors(thumbColor = Duet.colors.text, activeTrackColor = Duet.colors.text, inactiveTrackColor = Duet.colors.surfaceRaised),
                modifier = Modifier.fillMaxWidth().semantics { contentDescription = setting.label },
            )
        }
    } else if (setting.choices.isEmpty()) {
        ToggleRow(setting.label, detail, value?.booleanOrNull == true, enabled) { change(JsonPrimitive(it)) }
    } else {
        ChoiceRow(setting.label, setting.choices.map { it.label }, setting.choices.indexOfFirst { it.value == value }, enabled, detail, allowed) { change(setting.choices[it].value) }
    }
}
