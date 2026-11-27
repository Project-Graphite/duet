package com.projectgraphite.duet.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.ui.Modifier
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateCard
import com.projectgraphite.duet.feature.updates.UpdatesFeature

@Composable
fun AboutScreen(open: (String) -> Unit, back: () -> Unit) {
    val context = LocalContext.current
    val bundled = remember { context.assets.list(LEGAL).orEmpty().toSet() }
    PageScaffold("About", back) {
        Card {
            Text("Duet ${BuildConfig.VERSION_NAME}", style = Graphite.H3)
            Text("Project Graphite", style = Graphite.Small, color = Graphite.Muted)
        }
        UpdateCard(remember { context.feature<UpdatesFeature>() })
        Card {
            LEGAL_TEXTS.filter { (file, _) -> file in bundled }.forEach { (file, title) -> NavRow(title, null) { open(TEXT + file) } }
        }
    }
}

@Composable
fun TextScreen(file: String, back: () -> Unit) {
    val context = LocalContext.current
    val text = remember(file) {
        val raw = context.assets.open("$LEGAL/$file").bufferedReader().use { it.readText() }.replace("\r\n", "\n")
        if (!file.endsWith(".md")) raw else raw.split("\n\n").joinToString("\n\n") { block ->
            block.lines().map { it.trimEnd().removePrefix("### ").removePrefix("## ").removePrefix("# ") }
                .fold("") { text, line -> if (text.isEmpty()) line else if (line.startsWith("- ") || line.startsWith("* ")) "$text\n$line" else "$text $line" }
        }
    }
    PageScaffold(LEGAL_TEXTS.toMap()[file] ?: file, back) {
        SelectionContainer { Text(text, style = Graphite.Small) }
    }
}

@Composable
fun DisclosureScreen(link: Link, back: () -> Unit) {
    val pc by link.connectedPc.collectAsState()
    val agreed by link.disclosure.agreed.collectAsState()
    val name = pc?.name ?: "your PC"
    PageScaffold("Before you share", back) {
        Card {
            Text("When you agree, $name can:", style = Graphite.Body)
            Column(verticalArrangement = Arrangement.spacedBy(Graphite.Space1)) {
                listOf("show this phone's screen and play its sound", "use this phone's camera", "tap and type on this phone, if Control from your PC is set up", "get what you copy on this phone while phone-to-PC clipboard sync is on; Duet reads the clipboard only when you copy and keeps nothing").forEach { line ->
                    Row {
                        Text("•", style = Graphite.Body, modifier = Modifier.width(Graphite.Space4))
                        Text(line, style = Graphite.Body, modifier = Modifier.weight(1f))
                    }
                }
            }
        }
        Card {
            Text("It stays between this phone and $name. Nothing goes to the internet, to us or to anyone else.", style = Graphite.Body)
            Text("Duet shows a notification while it shares. Stop any time from that notification, from Duet on this phone or from your PC.", style = Graphite.Body)
            Text("You can unpair $name in Settings.", style = Graphite.Body)
        }
        if (agreed) {
            Text("You agreed.", style = Graphite.Small, color = Graphite.Muted)
        } else {
            GraphiteButton("I agree", ButtonStyle.Primary, true) {
                link.disclosure.agree()
                back()
            }
            GraphiteButton("Not now", ButtonStyle.Quiet, true, onClick = back)
        }
    }
}

private const val LEGAL = "legal"

private val LEGAL_TEXTS = listOf(
    "LICENSE" to "Licence",
    "PRIVACY.md" to "Privacy",
    "TERMS.md" to "Terms",
    "NOTICE" to "Open-source licences",
    "Apache-2.0.txt" to "Apache License 2.0",
)
