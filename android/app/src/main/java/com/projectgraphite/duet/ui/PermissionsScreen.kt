package com.projectgraphite.duet.ui

import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.Expandable
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.PageScaffold
import com.projectgraphite.duet.ui.design.Section
import com.projectgraphite.duet.ui.design.StatusLine
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun PermissionsScreen(link: Link, resumeCount: Int, back: () -> Unit) {
    val homes by link.homes.collectAsState(emptyList())
    val needs = rememberNeeds(link, resumeCount, homes)
    val missing = needs.all.filter { it in needs.missing }
    val allowed = needs.all - missing.toSet()
    PageScaffold("Permissions", back) {
        if (missing.isNotEmpty()) Section("Need access", needs.hint(missing), missing.map { need -> { NeedRow(need.title, need.why, false, need.optional, needs.label(need)) { needs.answer(need) } } })
        if (allowed.isNotEmpty()) Section("Allowed", rows = allowed.map { need -> { NeedRow(need.title, null, true, need.optional, needs.label(need)) { needs.answer(need) } } })
    }
}

@Composable
fun HandsFreeScreen(link: Link, back: () -> Unit) {
    val homes by link.homes.collectAsState(emptyList())
    val status by link.status.collectAsState()
    val extras = homes.flatMap(FeatureHome::extras)
    PageScaffold("Hands-free extras", back) {
        Text("Optional. Set up once from Duet on your PC.", style = TypeScale.small, color = Duet.colors.textMuted)
        CardRows(extras.map { extra ->
            {
                val (more, setMore) = rememberExpanded("extra.${extra.title}")
                Expandable(
                    extra.title, more, { setMore(!more) },
                    badge = {
                        when (extra.state) {
                            ExtraState.On -> StatusLine("On", Duet.colors.positive)
                            ExtraState.Off -> StatusLine("Off", Duet.colors.textMuted)
                            ExtraState.Reset -> StatusLine("Turned off", Duet.colors.warning)
                        }
                    },
                ) {
                    if (extra.state == ExtraState.Reset && !status.away) Text("Turned off since setup. Duet on your PC can turn it back on.", style = TypeScale.small)
                    Text(extra.detail, style = TypeScale.small, color = Duet.colors.textMuted)
                    extra.action?.let { ActionButton(it, ButtonStyle.Secondary, compact = true) }
                }
            }
        })
    }
}
