package com.projectgraphite.duet.feature.beacon

import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.produceState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.*
import kotlinx.coroutines.delay

@Composable
internal fun StateDot(tone: AgentTone, modifier: Modifier = Modifier) {
    val colour = toneColour(tone)
    val pulse = if (tone != AgentTone.Working || Duet.reducedMotion) null else rememberInfiniteTransition(label = "working").animateFloat(PULSE_LOW, 1f, infiniteRepeatable(tween(PULSE_MILLIS), RepeatMode.Reverse), label = "pulse")
    Box(modifier.size(14.dp), contentAlignment = Alignment.Center) {
        if (tone == AgentTone.Attention) Box(Modifier.size(14.dp).border(1.5.dp, colour.copy(alpha = 0.45f), CircleShape))
        Box(Modifier.size(8.dp).graphicsLayer { alpha = pulse?.value ?: 1f }.background(colour, CircleShape))
    }
}

@Composable
internal fun SessionLine(session: AgentSession, now: Long, modifier: Modifier = Modifier, open: () -> Unit) {
    val summary = when {
        session.state == "error" && session.error.isNotEmpty() -> session.error
        session.activity.isNotEmpty() -> session.activity
        else -> rememberPlain(session.lastMessage)
    }.lineSequence().firstOrNull { it.isNotBlank() }.orEmpty().trim()
    Row(
        modifier.fillMaxWidth().heightIn(min = Size.bar).tapRow(Modifier.clickable(role = Role.Button, onClickLabel = stringResource(R.string.beacon_open), onClick = open)),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(Space.m),
    ) {
        StateDot(stateTone(session.state))
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                Text(session.name.ifEmpty { stringResource(R.string.beacon_session) }, style = TypeScale.bodyStrong, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                session.lastEventMs?.let { Text(ago(it, now).asString(), style = TypeScale.caption, color = Duet.colors.textFaint) }
            }
            StatusText(
                listOf(session.project.takeIf { session.title.isNotEmpty() }.orEmpty(), summary).filter { it.isNotEmpty() }.joinToString(" · ").ifEmpty { session.provider() },
                TypeScale.small, if (session.state == "error") Duet.colors.danger else Duet.colors.textMuted, maxLines = 1,
            )
        }
    }
}

@Composable
internal fun toneColour(tone: AgentTone) = when (tone) {
    AgentTone.Attention -> Duet.colors.warning
    AgentTone.Working -> Duet.colors.text
    AgentTone.Done -> Duet.colors.positive
    AgentTone.Error -> Duet.colors.danger
    AgentTone.Calm -> Duet.colors.textMuted
}

@Composable
internal fun AgentSession.provider() = providerName ?: stringResource(R.string.beacon_external_agent)

@Composable
internal fun rememberNow() = produceState(System.currentTimeMillis()) {
    while (true) {
        delay(NOW_MILLIS)
        value = System.currentTimeMillis()
    }
}

private const val NOW_MILLIS = 30_000L
private const val PULSE_LOW = 0.3f
private const val PULSE_MILLIS = 900
