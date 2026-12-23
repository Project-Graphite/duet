package com.projectgraphite.duet.feature.beacon

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.*
import kotlinx.coroutines.delay

@Composable
internal fun rememberMarkdown(text: String, links: Boolean = false, blocks: Boolean = true) =
    remember(text, links, blocks) { markdown(text, links, blocks) }

@Composable
internal fun StateDot(tone: AgentTone, modifier: Modifier = Modifier) {
    val colour = toneColour(tone)
    Box(modifier.size(14.dp), contentAlignment = Alignment.Center) {
        if (tone == AgentTone.Attention) Box(Modifier.size(14.dp).border(1.5.dp, colour.copy(alpha = 0.45f), CircleShape))
        Box(Modifier.size(8.dp).background(colour, CircleShape))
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
