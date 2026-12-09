package com.projectgraphite.duet.ui

import android.text.format.DateUtils
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.res.stringResource
import com.projectgraphite.duet.R
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.EmptyState
import com.projectgraphite.duet.ui.design.LargeTitle
import com.projectgraphite.duet.ui.design.ListRow
import com.projectgraphite.duet.ui.design.ListScaffold
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun FilesScreen(link: Link, resumeCount: Int) {
    val context = LocalContext.current
    val feature = remember { context.feature<FilesFeature>() }
    val history by feature.history.collectAsState()
    val status by link.status.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val needs = rememberNeeds(link, resumeCount, homes)
    val missing = homes.getOrNull(link.features.indexOf(feature))?.needs.orEmpty().filter { it in needs.missing }
    ListScaffold(null, null) {
        item("header") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                LargeTitle(stringResource(R.string.ui_files_title), Modifier.weight(1f))
                DuetButton(stringResource(R.string.ui_files_send), ButtonStyle.Primary, status.unavailable == null, compact = true) { feature.sendFiles(context) }
            }
        }
        item("note") {
            Column {
                status.unavailable?.let { Text(it.asString(), style = TypeScale.small, color = Duet.colors.textMuted) }
                Text(stringResource(R.string.ui_files_saved_to), style = TypeScale.small, color = Duet.colors.textMuted)
            }
        }
        if (missing.isNotEmpty()) {
            item("storage") {
                CardRows(missing.map { need -> { NeedRow(need.title, need.why, false, need.optional, needs.label(need)) { needs.answer(need) } } })
            }
        }
        if (history.isEmpty()) {
            item("empty") { EmptyState(DuetIcons.folder, stringResource(R.string.ui_files_empty_title), stringResource(R.string.ui_files_empty_detail)) }
        }
        items(history.size, key = { "${history[it].at}:${history[it].name}:${history[it].sent}" }) { index ->
            val transfer = history[index]
            ListRow(
                if (transfer.sent) DuetIcons.upload else DuetIcons.download,
                transfer.name,
                stringResource(if (transfer.sent) R.string.ui_files_sent_at else R.string.ui_files_received_at, DateUtils.getRelativeTimeSpanString(transfer.at, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS)),
                Modifier.animateItem(),
                onClick = transfer.uri?.let { { feature.openReceived(context, transfer) } },
            )
        }
    }
}
