package com.projectgraphite.duet.feature.mods

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.*

@Composable
private fun EachWidget(feature: ModsFeature, open: (String) -> Unit, content: @Composable (mod: LiveMod, widget: ModWidget, seen: ModSeen, blocks: List<ModBlock>) -> Unit) {
    val mods by feature.state.collectAsState()
    mods.mods.forEach { mod ->
        mod.widgets.orEmpty().filterNot { it.page }.forEach { widget ->
            key(mod.id, widget.id) {
                val seen = rememberSeen(feature, ModPlace(mod.id, widget.id), widget.filters.orEmpty(), null) { with, _ -> open(modRoute(mod, with)!!) }
                content(mod, widget, seen, remember(seen.laid) { blocks(seen.laid) })
            }
        }
    }
}

@Composable
fun AskingMods(feature: ModsFeature, open: (String) -> Unit) = EachWidget(feature, open) { _, _, seen, blocks ->
    if (!seen.acting.away) blocks.filterIsInstance<ModBlock.Ask>().forEach { key(it.key) { ModBlockView(it, seen.acting, seen.laid) } }
}

@Composable
fun ModWidgets(feature: ModsFeature, open: (String) -> Unit) = EachWidget(feature, open) { mod, widget, seen, blocks ->
    val left = if (seen.acting.away) blocks else blocks.filterNot { it is ModBlock.Ask }
    val words = (mod.trouble ?: seen.view?.problem)?.takeIf { mod.widgets.orEmpty().none { it.page } }
    if (left.isEmpty() && seen.kept.isEmpty() && words == null) return@EachWidget
    var all by rememberSaveable { mutableStateOf(false) }
    Column {
        val page = mod.front?.takeIf { it.page }
        Row(
            Modifier.fillMaxWidth().then(if (page != null) Modifier.heightIn(min = Size.touch).tapRow(Modifier.clickable(role = Role.Button) { open(modPage(mod, page)) }) else Modifier.padding(bottom = Space.s)),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.xs),
        ) {
            Text(seen.view?.title?.ifEmpty { null } ?: widget.name, Modifier.weight(1f).semantics { heading() }, Duet.colors.textMuted, style = TypeScale.label)
            if (page != null) Chevron(forwardChevronDegrees())
        }
        (if (seen.acting.away) stringResource(R.string.mod_last_seen) else words)?.let { Text(it, Modifier.padding(bottom = Space.s), Duet.colors.textMuted, style = TypeScale.small) }
        (if (all) left else left.take(SHOWN)).forEach { key(it.key) { ModBlockView(it, seen.acting, seen.laid) } }
        seen.kept.forEach { key(it.once) { ModLeaving(it, seen.acting) } }
        if (left.size > SHOWN && !all) DuetButton(stringResource(R.string.mod_show_all), ButtonStyle.Quiet, true, compact = true) { all = true }
        seen.view?.note?.ifEmpty { null }?.let { Text(it, Modifier.padding(top = Space.s), Duet.colors.textMuted, style = TypeScale.small) }
        val buttons = seen.view?.buttons.orEmpty()
        if (buttons.isNotEmpty()) ModButtons(buttons, seen.place, seen.acting, seen.laid, Modifier.padding(top = Space.s))
    }
}

private const val SHOWN = 12
