package com.projectgraphite.duet.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.InputTransformation
import androidx.compose.foundation.text.input.clearText
import androidx.compose.foundation.text.input.maxLengthTrim
import androidx.compose.foundation.text.input.rememberTextFieldState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Heading
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.Note
import com.projectgraphite.duet.core.TextEntry
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.Link

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun FeaturePageScreen(link: Link, id: String, back: () -> Unit) {
    val homes by link.homes.collectAsState(null)
    val page = homes?.flatMap(FeatureHome::pages)?.firstOrNull { it.id == id }
    val watching = page?.watching
    DisposableEffect(watching) {
        watching?.invoke(true)
        onDispose { watching?.invoke(false) }
    }
    PageScaffold(page?.title ?: "", back) {
        if (homes != null && page == null) Text("Not available right now.", style = Graphite.Body, color = Graphite.Muted)
        page?.blocks?.forEach { block ->
            when (block) {
                is Heading -> Text(block.text, style = Graphite.H2, modifier = Modifier.semantics { heading() })
                is Note -> Text(block.text, style = Graphite.Body, color = Graphite.Muted)
                is Item -> Card(accent = if (block.actions.isNotEmpty() && block.tone != Tone.Calm) toneColor(block.tone) else null) {
                    ItemRow(block.title, null, badge = block.value?.takeIf { it.isNotEmpty() }?.let { value -> { StatusBadge(value, toneColor(block.tone)) } })
                    block.detail?.takeIf { it.isNotEmpty() }?.let { Text(it, style = Graphite.Small, color = Graphite.Muted, maxLines = 40) }
                    if (block.actions.isNotEmpty()) {
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(Graphite.Space2), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                            block.actions.forEach { ActionButton(it, ButtonStyle.Secondary, compact = true) }
                        }
                    }
                }
                is TextEntry -> Entry(block)
            }
        }
    }
}

@Composable
private fun Entry(entry: TextEntry) {
    val text = rememberTextFieldState()
    Column(verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
        Text(entry.label, style = Graphite.Small, color = Graphite.Muted)
        Surface(color = Graphite.Surface, shape = Graphite.FieldShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
            BasicTextField(
                state = text,
                inputTransformation = InputTransformation.maxLengthTrim(entry.maxLength),
                textStyle = Graphite.Body.copy(color = Graphite.Ink),
                cursorBrush = SolidColor(Graphite.Ink),
                modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(Graphite.Space3).semantics { contentDescription = entry.label },
            )
        }
        ActionButton(HomeAction("Send", if (text.text.isBlank()) "Type a message first" else null, "Sent") {
            entry.send(text.text.toString())
            text.clearText()
        }, ButtonStyle.Secondary, compact = true, showReason = false)
    }
}
