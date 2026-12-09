package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import com.projectgraphite.duet.ui.design.*

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.ui.Modifier
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.CHANGELOG
import com.projectgraphite.duet.feature.updates.UpdateCard
import com.projectgraphite.duet.feature.updates.UpdatesFeature

@Composable
fun AboutScreen(open: (String) -> Unit, back: () -> Unit) {
    val context = LocalContext.current
    val bundled = remember { context.assets.list(LEGAL).orEmpty().toSet() }
    PageScaffold(stringResource(R.string.about_title), back) {
        Card {
            Text(stringResource(R.string.about_version, BuildConfig.VERSION_NAME), style = TypeScale.headline)
            Text("Project Graphite", style = TypeScale.small, color = Duet.colors.textMuted)
        }
        UpdateCard(remember { context.feature<UpdatesFeature>() })
        CardRows(listOf { NavRow(stringResource(R.string.about_changelog), null) { open(CHANGELOG) } })
        CardRows(LEGAL_TEXTS.filter { (file, _) -> file in bundled }.map { (file, title) -> { NavRow(stringResource(title), null) { open(TEXT + file) } } })
    }
}

@Composable
fun TextScreen(file: String, open: (String) -> Unit, back: () -> Unit) {
    val context = LocalContext.current
    val text = remember(file) {
        val raw = context.assets.open("$LEGAL/$file").bufferedReader().use { it.readText() }.replace("\r\n", "\n")
        if (!file.endsWith(".md")) raw else raw.split("\n\n").joinToString("\n\n") { block ->
            block.lines().map { it.trimEnd().removePrefix("### ").removePrefix("## ").removePrefix("# ") }
                .fold("") { text, line -> if (text.isEmpty()) line else if (line.startsWith("- ") || line.startsWith("* ")) "$text\n$line" else "$text $line" }
        }
    }
    PageScaffold(LEGAL_TEXTS.toMap()[file]?.let { stringResource(it) } ?: if (file == APACHE) "Apache License 2.0" else file, back) {
        SelectionContainer { Text(text, style = TypeScale.small) }
        if (file == "NOTICE") CardRows(listOf { NavRow("Apache License 2.0", null) { open(TEXT + APACHE) } })
    }
}

@Composable
fun DisclosureScreen(link: Link, back: () -> Unit) {
    val pc by link.connectedPc.collectAsState()
    val agreed by link.disclosure.agreed.collectAsState()
    val name = pc?.name ?: stringResource(R.string.about_your_pc)
    PageScaffold(stringResource(R.string.about_before_you_share), back) {
        Card {
            Text(stringResource(R.string.about_when_you_agree, name), style = TypeScale.body)
            Column(verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                listOf(stringResource(R.string.about_can_screen), stringResource(R.string.about_can_camera), stringResource(R.string.about_can_control), stringResource(R.string.about_can_clipboard)).forEach { line ->
                    Row {
                        Text("•", style = TypeScale.body, modifier = Modifier.width(Space.l))
                        Text(line, style = TypeScale.body, modifier = Modifier.weight(1f))
                    }
                }
            }
        }
        Card {
            Text(stringResource(R.string.about_encrypted, name), style = TypeScale.body)
            Text(stringResource(R.string.about_notification), style = TypeScale.body)
            Text(stringResource(R.string.about_unpair, name), style = TypeScale.body)
        }
        if (agreed) {
            Text(stringResource(R.string.about_agreed), style = TypeScale.small, color = Duet.colors.textMuted)
        } else {
            DuetButton(stringResource(R.string.about_i_agree), ButtonStyle.Primary, true, Modifier.fillMaxWidth()) {
                link.disclosure.agree()
                back()
            }
            DuetButton(stringResource(R.string.about_not_now), ButtonStyle.Quiet, true, Modifier.fillMaxWidth(), onClick = back)
        }
    }
}

private const val LEGAL = "legal"

private val LEGAL_TEXTS = listOf(
    "LICENSE" to R.string.about_license,
    "PRIVACY.md" to R.string.about_privacy,
    "TERMS.md" to R.string.about_terms,
    "NOTICE" to R.string.about_open_source,
)

private const val APACHE = "Apache-2.0.txt"
