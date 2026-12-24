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
import androidx.compose.material3.Text
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.SliderState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import com.projectgraphite.duet.ui.design.Expandable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.mutableStateOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.BANKING_SAFE
import com.projectgraphite.duet.core.CLIPBOARD_MODE
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.SharedSetting
import com.projectgraphite.duet.core.phoneToPcIsManual
import com.projectgraphite.duet.core.scrcpyUnavailableReason
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.audio.AUDIO_OVER
import com.projectgraphite.duet.feature.audio.AUDIO_OVER_SCRCPY
import com.projectgraphite.duet.feature.audio.SILENCE_PHONE_AUDIO
import com.projectgraphite.duet.feature.grants.GrantsFeature
import com.projectgraphite.duet.feature.notifications.KeywordFilterRow
import com.projectgraphite.duet.feature.notifications.QUIET
import com.projectgraphite.duet.feature.notifications.QUIET_FROM
import com.projectgraphite.duet.feature.notifications.QUIET_TO
import com.projectgraphite.duet.feature.screen.SCREEN_METHOD
import com.projectgraphite.duet.feature.screen.SCREEN_METHOD_SCRCPY
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Beside
import com.projectgraphite.duet.ui.design.Chevron
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.tapRow
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.forwardChevronDegrees
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.Space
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

@Composable
fun ValueRow(title: String, value: String?, icon: ImageVector? = null, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(role = Role.Button, onClick = onClick)), verticalAlignment = Alignment.CenterVertically) {
        icon?.let {
            DuetIcon(it, null, tint = Duet.colors.textMuted)
            Spacer(Modifier.width(Space.m))
        }
        Beside(Modifier.weight(1f), start = { Text(title, style = TypeScale.bodyStrong) }) {
            value?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.End) }
        }
        Spacer(Modifier.width(Space.s))
        Chevron(forwardChevronDegrees())
    }
}

@Composable
fun ColumnScope.FeatureBody(link: Link, homes: List<FeatureHome>, needs: Needs, module: String, icon: ImageVector) {
    val status by link.status.collectAsState()
    val values by link.settings.values.collectAsState()
    val route by link.connectedRoute.collectAsState()
    val feature = link.features.first { it.module?.id == module }
    val home = homes.getOrNull(link.features.indexOf(feature)) ?: return
    val connected = status.state == LinkState.Connected
    val scrcpyControls = stringResource(R.string.ui_scrcpy_controls)
    val needsHandsFreeBanking = stringResource(R.string.ui_needs_hands_free_banking)
    val ready = stringResource(R.string.ui_ready)
    val turnOnControl = stringResource(R.string.ui_turn_on_control)
    val audioWithoutSharing = stringResource(R.string.ui_audio_without_sharing)
    home.card?.let { StatusCard(it, icon) }
    status.limits?.takeIf { module == "screen" || module == "camera" }?.let { Text(stringResource(it), style = TypeScale.small, color = Duet.colors.textMuted) }
    val advertised by link.settings.advertised.collectAsState()
    val audioUsesScrcpy = values[AUDIO_OVER]?.contentOrNull == AUDIO_OVER_SCRCPY
    val settings = feature.settings.filter {
        (it.range == null || it.id in advertised) && (it.id != SILENCE_PHONE_AUDIO || !audioUsesScrcpy)
    }
    val quiet = values[QUIET]?.booleanOrNull == true
    val hands = LocalContext.current.feature<GrantsFeature>().grants.value
    val onWifi = connected && route == RouteKind.WiFi
    val row: @Composable (SharedSetting) -> Unit = { setting ->
        val detail = when (setting.id) {
            SCREEN_METHOD -> scrcpyUnavailableReason(onWifi, hands.secureSettings)?.let { stringResource(it) }
            AUDIO_OVER -> if (audioUsesScrcpy) audioWithoutSharing else null
            CLIPBOARD_MODE -> stringResource(R.string.clipboard_manual_note).takeIf { values.phoneToPcIsManual() }
            else -> null
        }
        SettingRow(setting, values[setting.id], setting.owner == Owner.Phone || connected, detail, if (setting.id == SCREEN_METHOD) listOf(true, onWifi && hands.secureSettings) else null) { link.settings.change(setting.id, it) }
    }
    val (tuning, plain) = settings.filter { quiet || it.id != QUIET_FROM && it.id != QUIET_TO }.partition { it.id in TUNING }
    val rows = buildList<@Composable () -> Unit> {
        if (module == "screen") add {
            Column {
                Text(stringResource(R.string.ui_control_from_pc), style = TypeScale.bodyStrong)
                Text(
                    when {
                        values[SCREEN_METHOD]?.contentOrNull == SCREEN_METHOD_SCRCPY -> scrcpyControls
                        values[BANKING_SAFE]?.booleanOrNull == true && !hands.secureSettings -> needsHandsFreeBanking
                        hands.accessibility || hands.secureSettings -> ready
                        else -> turnOnControl
                    },
                    style = TypeScale.small,
                    color = Duet.colors.textMuted,
                )
            }
        }
        plain.forEach { setting -> add { row(setting) } }
        if (module == "notifications") add { KeywordFilterRow(LocalContext.current.feature()) }
        if (tuning.isNotEmpty()) add {
            var more by rememberSaveable(module) { mutableStateOf(false) }
            Expandable(stringResource(R.string.ui_more_options), more, { more = !more }) { CardRows(tuning.map { setting -> { row(setting) } }, plain = true) }
        }
    }
    if (rows.isNotEmpty()) {
        if (!connected && settings.any { it.owner == Owner.Pc }) Text(stringResource(R.string.ui_connect_to_change), style = TypeScale.small, color = Duet.colors.textMuted)
        CardRows(rows, plain = true)
    }
    val missing = home.needs.filter { it in needs.missing }
    if (missing.isNotEmpty()) Section(stringResource(R.string.ui_before_you_start), needs.hint(missing), missing.map { need -> { NeedRow(need.title, need.why, false, need.optional, needs.label(need)) { needs.answer(need) } } }, plain = true)
}

@Composable
private fun StatusCard(card: FeatureCard, icon: ImageVector) {
    val tone = toneColor(card.tone)
    Column(verticalArrangement = Arrangement.spacedBy(Space.m)) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m)) {
            DuetIcon(icon, null, tint = tone)
            StatusText(card.actions.firstOrNull()?.unavailable ?: card.state, TypeScale.bodyStrong, tone, Modifier.weight(1f))
        }
        card.detail?.let { Text(it, style = TypeScale.body, color = Duet.colors.textMuted) }
        card.actions.filter { it.unavailable == null }.forEachIndexed { position, action ->
            ActionButton(action, if (position == 0) ButtonStyle.Primary else ButtonStyle.Secondary)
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
                Text(stringResource(R.string.ui_percent, slider.value.roundToInt()), style = TypeScale.small, color = Duet.colors.textMuted)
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

private val TUNING = setOf(SCREEN_METHOD, "screen.fps", "screen.size", AUDIO_OVER, SILENCE_PHONE_AUDIO, "camera.orientation", "camera.quality", "camera.fps")
