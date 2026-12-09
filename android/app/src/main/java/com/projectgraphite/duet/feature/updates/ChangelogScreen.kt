package com.projectgraphite.duet.feature.updates

import androidx.compose.foundation.lazy.items
import com.projectgraphite.duet.R
import androidx.compose.ui.res.stringResource
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.ListScaffold
import com.projectgraphite.duet.ui.design.NavRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.markdown
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle

internal const val CHANGELOG = "changelog"
private val releaseHeading = Regex("(?m)^## (\\d+\\.\\d+\\.\\d+) - (\\d{4}-\\d{2}-\\d{2})[ \\t]*$")
private val continuation = Regex("\\n {2,}(?!(?:[-+*]|\\d+\\.) )(?=\\S)")

private class ChangelogRelease(val version: String, val date: String, val notes: String)

private fun changelog(text: String): List<ChangelogRelease> {
    val source = text.replace("\r\n", "\n")
    val headings = releaseHeading.findAll(source).toList()
    val date = DateTimeFormatter.ofLocalizedDate(FormatStyle.MEDIUM)
    return headings.mapIndexed { index, heading ->
        ChangelogRelease(
            heading.groupValues[1],
            LocalDate.parse(heading.groupValues[2]).format(date),
            source.substring(heading.range.last + 1, headings.getOrNull(index + 1)?.range?.first ?: source.length)
                .trim().replace(continuation, " "),
        )
    }
}

@Composable
internal fun ChangelogScreen(version: String?, open: (String) -> Unit, back: () -> Unit) {
    val assets = LocalContext.current.assets
    val releases = remember(assets) { assets.open("CHANGELOG.md").bufferedReader().use { changelog(it.readText()) } }
    val release = releases.firstOrNull { it.version == version }
    if (release == null) {
        ListScaffold(stringResource(R.string.updates_changelog), back) {
            items(releases, key = { it.version }) { entry ->
                NavRow(stringResource(R.string.updates_duet_version, entry.version), entry.date) { open("$CHANGELOG/${entry.version}") }
            }
        }
    } else {
        PageScaffold(stringResource(R.string.updates_duet_version, release.version), back) {
            Text(release.date, style = TypeScale.small, color = Duet.colors.textMuted)
            val notes = remember(release.notes) { markdown(release.notes, links = true) }
            SelectionContainer { Text(notes, style = TypeScale.body) }
        }
    }
}
