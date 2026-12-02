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
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.CHANGELOG
import com.projectgraphite.duet.feature.updates.UpdateCard
import com.projectgraphite.duet.feature.updates.UpdatesFeature

@Composable
fun AboutScreen(open: (String) -> Unit, back: () -> Unit) {
    val context = LocalContext.current
    val bundled = remember { context.assets.list(LEGAL).orEmpty().toSet() }
    PageScaffold("About", back) {
        Card {
            Text("Duet ${BuildConfig.VERSION_NAME}", style = TypeScale.headline)
            Text("Project Graphite", style = TypeScale.small, color = Duet.colors.textMuted)
        }
        UpdateCard(remember { context.feature<UpdatesFeature>() })
        CardRows(listOf { NavRow("Changelog", null) { open(CHANGELOG) } })
        CardRows(LEGAL_TEXTS.filter { (file, _) -> file in bundled }.map { (file, title) -> { NavRow(title, null) { open(TEXT + file) } } })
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
    PageScaffold(LEGAL_TEXTS.toMap()[file] ?: if (file == APACHE) "Apache License 2.0" else file, back) {
        SelectionContainer { Text(text, style = TypeScale.small) }
        if (file == "NOTICE") CardRows(listOf { NavRow("Apache License 2.0", null) { open(TEXT + APACHE) } })
    }
}

@Composable
fun DisclosureScreen(link: Link, back: () -> Unit) {
    val pc by link.connectedPc.collectAsState()
    val agreed by link.disclosure.agreed.collectAsState()
    val name = pc?.name ?: "your PC"
    PageScaffold("Before you share", back) {
        Card {
            Text("When you agree, $name can:", style = TypeScale.body)
            Column(verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                listOf("show this phone's screen and play its sound", "use this phone's camera", "tap and type on this phone, if Control from your PC is set up", "get what you copy on this phone while phone-to-PC clipboard sync is on; Duet reads the clipboard only when you copy and keeps nothing").forEach { line ->
                    Row {
                        Text("•", style = TypeScale.body, modifier = Modifier.width(Space.l))
                        Text(line, style = TypeScale.body, modifier = Modifier.weight(1f))
                    }
                }
            }
        }
        Card {
            Text("It stays encrypted between this phone and $name, including over the internet in Away mode.", style = TypeScale.body)
            Text("Duet shows a notification while it shares. Stop any time from that notification, from Duet on this phone or from your PC.", style = TypeScale.body)
            Text("You can unpair $name in Settings.", style = TypeScale.body)
        }
        if (agreed) {
            Text("You agreed.", style = TypeScale.small, color = Duet.colors.textMuted)
        } else {
            DuetButton("I agree", ButtonStyle.Primary, true, Modifier.fillMaxWidth()) {
                link.disclosure.agree()
                back()
            }
            DuetButton("Not now", ButtonStyle.Quiet, true, Modifier.fillMaxWidth(), onClick = back)
        }
    }
}

private const val LEGAL = "legal"

private val LEGAL_TEXTS = listOf(
    "LICENSE" to "License",
    "PRIVACY.md" to "Privacy",
    "TERMS.md" to "Terms",
    "NOTICE" to "Open-source licenses",
)

private const val APACHE = "Apache-2.0.txt"
