package com.projectgraphite.duet.feature.mods

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyItemScope
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.material3.Text
import androidx.compose.material3.VerticalDivider
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.Stable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.Saver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.runtime.snapshots.Snapshot
import androidx.compose.runtime.snapshots.SnapshotStateMap
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.LifecycleStartEffect
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.ui.design.*
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonElement

@Composable
internal fun OnScreen(feature: ModsFeature, place: ModPlace) = LifecycleStartEffect(place) {
    feature.show(place)
    onStopOrDispose { feature.hide(place) }
}

@Stable
internal class ModSeen(
    val place: ModPlace, val content: PlaceContent?, val laid: List<Laid>, val kept: List<KeptText>, val acting: ModActing,
    val filters: List<ModFilter>, val filtered: SnapshotStateMap<String, String>,
) {
    val view get() = content?.view
}

private inline fun <reified T> mapSaver() = Saver<SnapshotStateMap<String, T>, String>({ DuetJson.encodeToString(it.toMap()) }, { saved -> mutableStateMapOf<String, T>().apply { putAll(DuetJson.decodeFromString<Map<String, T>>(saved)) } })

@Composable
internal fun rememberSeen(feature: ModsFeature, place: ModPlace, filters: List<ModFilter>, selected: JsonElement?, open: (JsonElement, ModButton?) -> Unit): ModSeen {
    OnScreen(feature, place)
    val contents by feature.contents.collectAsState()
    val texts by feature.texts.collectAsState()
    val link by feature.status.collectAsState()
    val asking = feature.asking.collectAsState()
    val now = rememberNow()
    val filtered = rememberSaveable(place, saver = mapSaver<String>()) { mutableStateMapOf() }
    val picks = rememberSaveable(place, saver = mapSaver<List<String>>()) { mutableStateMapOf() }
    var unfolded by rememberSaveable(place, stateSaver = Saver<Set<ModPlace>, String>({ DuetJson.encodeToString(it) }, { DuetJson.decodeFromString<Set<ModPlace>>(it) })) { mutableStateOf(emptySet()) }
    val content = contents[place]
    val inside = unfolded.associateWith { contents[it] }
    val laid = remember(content, inside, unfolded, filtered.toMap()) {
        laid(place, fitting(content?.rows.orEmpty(), filtered), unfolded, inside.entries.mapNotNull { (at, content) -> content?.let { at to it } }.toMap())
    }
    laid.mapNotNull { it.unfolds?.takeIf(unfolded::contains) }.distinct().forEach { key(it) { OnScreen(feature, it) } }
    val kept = remember(texts, content) { feature.kept(place, content?.view, texts) }
    val opened by rememberUpdatedState(open)
    val away = link.state != LinkState.Connected
    val alive = !away && content?.view?.now == true
    return remember(content, laid, kept, away, unfolded, selected) {
        ModSeen(place, content, laid, kept, ModActing(feature, away, alive, picks, now, asking, selected, { unfolded = if (it in unfolded) unfolded - it else unfolded + it }, unfolded) { with, button -> opened(with, button) }, filters, filtered)
    }
}

@Composable
internal fun ModPage(feature: ModsFeature, mod: LiveMod, widget: ModWidget?, navigation: PageNavigation) {
    val route = modPage(mod, widget)
    val list = widget?.let { ModPlace(mod.id, it.id) }
    BoxWithConstraints(Modifier.fillMaxSize().background(Duet.colors.background)) {
        if (maxWidth < SPLIT_FROM || list == null) {
            val place = navigation.argument?.let { ModPlace(mod.id, with = DuetJson.parseToJsonElement(it)) } ?: list
            if (place == null) return@BoxWithConstraints Blank(modIcon(mod.icon), mod.name)
            key(place) { ModPane(feature, mod, place, widget?.takeIf { place == list }, navigation.back, null) { navigation.open("$route/$it") } }
            return@BoxWithConstraints
        }
        var picked by rememberSaveable(navigation.argument) { mutableStateOf(listOfNotNull(navigation.argument)) }
        val selected = remember(picked) { picked.firstOrNull()?.let(DuetJson::parseToJsonElement) }
        Row(Modifier.fillMaxSize()) {
            Box(Modifier.width(LIST_WIDTH).fillMaxHeight().consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.End))) {
                ModPane(feature, mod, list, widget, navigation.back, selected) { picked = listOf(it.toString()) }
            }
            VerticalDivider(color = Duet.colors.outline)
            Box(Modifier.weight(1f).fillMaxHeight().consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.Start))) {
                val shown = picked.lastOrNull()
                if (shown == null) {
                    Blank(modIcon(widget.icon ?: mod.icon), stringResource(R.string.mod_pick))
                } else {
                    val place = remember(shown) { ModPlace(mod.id, with = DuetJson.parseToJsonElement(shown)) }
                    key(place) { ModPane(feature, mod, place, null, if (picked.size > 1) { { picked = picked.dropLast(1) } } else null, null, { picked = picked.dropLast(1) }) { picked = picked + it.toString() } }
                }
            }
        }
    }
}

@Composable
private fun Blank(icon: ImageVector, words: String) = Box(Modifier.fillMaxSize().safeDrawingPadding(), contentAlignment = Alignment.Center) { EmptyState(icon, words) }

@Composable
private fun ModPane(feature: ModsFeature, mod: LiveMod, place: ModPlace, widget: ModWidget?, back: (() -> Unit)?, selected: JsonElement?, closed: () -> Unit = { back?.invoke() }, open: (JsonElement) -> Unit) {
    var sheet by rememberSaveable { mutableStateOf<String?>(null) }
    val seen = rememberSeen(feature, place, widget?.filters.orEmpty(), selected) { with, button -> if (button == null || widget != null) open(with) else sheet = with.toString() }
    val end by rememberUpdatedState(closed)
    LaunchedEffect(place) { feature.closed.collect { if (it == place) end() } }
    var talks by rememberSaveable { mutableStateOf(false) }
    if (!talks && (seen.kept.isNotEmpty() || seen.content?.earlier != null || seen.laid.any { (it.row as? WordsRow)?.said == true })) talks = true
    val writing = remember(seen.laid) { written(seen.laid) }
    val shown = remember(seen.laid) { writing?.let { seen.laid.takeWhile { laid -> laid !== it.write } } ?: seen.laid }
    val list = rememberLazyListState()
    val scope = rememberCoroutineScope()
    val limit = Modifier.widthIn(max = READING_WIDTH).fillMaxWidth()
    Column(Modifier.fillMaxSize().safeDrawingPadding(), horizontalAlignment = Alignment.CenterHorizontally) {
        TopBar(seen.view?.title?.ifEmpty { null } ?: widget?.name ?: mod.name, back, { if (talks || list.canScrollBackward) 1f else 0f }, { Under(seen, mod, if (back == null) Space.l + Space.xs else Size.touch + Space.s) }) { seen.view?.let { ViewButtons(it.buttons, seen) } }
        Box(Modifier.weight(1f).then(limit)) {
            when {
                seen.content == null || seen.view?.problem != null || seen.laid.isEmpty() && seen.kept.isEmpty() -> Vacant(feature, mod, widget, seen)
                talks -> Talk(feature, seen, shown, list)
                else -> Rows(seen, shown, list)
            }
        }
        writing?.let { ready ->
            Box(limit.padding(horizontal = Space.m, vertical = Space.s)) {
                key(ready.write.place, ready.write.key) { ModWrite(ready.write, ready.write.row as WriteRow, seen.acting, seen.laid, ready.notes) { if (talks) scope.launch { list.animateScrollToItem(0) } } }
            }
        }
    }
    sheet?.let { ModSheet(feature, mod, it) { sheet = null } }
}

@Composable
private fun Under(seen: ModSeen, mod: LiveMod, start: Dp) {
    val standing = if (seen.content == null) null else if (seen.acting.away) stringResource(R.string.mod_last_seen) else mod.trouble
    Column(Modifier.fillMaxWidth().animatedSize().padding(start = start, end = Space.l)) {
        seen.view?.note?.ifEmpty { null }?.let { Text(it, Modifier.padding(bottom = Space.s), Duet.colors.textMuted, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis) }
        standing?.let { StatusText(it, TypeScale.small, if (seen.acting.away) Duet.colors.textMuted else Duet.colors.warning, Modifier.padding(bottom = Space.s)) }
    }
}

@Composable
private fun RowScope.ViewButtons(buttons: List<ModButton>, seen: ModSeen) {
    val (before, behind) = buttons.sortedBy { it.icon.isNotEmpty() }.let { it.takeLast(BUTTONS) to it.dropLast(BUTTONS) }
    var more by rememberSaveable { mutableStateOf(false) }
    before.forEach { button ->
        if (button.icon.isEmpty()) ModAction(button, seen.place, seen.acting, seen.laid, ButtonStyle.Quiet, compact = true)
        else ModAction(button, seen.place, seen.acting, seen.laid, ButtonStyle.Quiet) { enabled, run -> IconAction(modIcon(button.icon), button.title, enabled = enabled, tint = if (button.strong) Duet.colors.text else Duet.colors.textMuted, onClick = run) }
    }
    if (behind.isNotEmpty()) IconAction(DuetIcons.more, stringResource(R.string.mod_more), tint = Duet.colors.textMuted) { more = true }
    if (more) Sheet(stringResource(R.string.mod_more), { more = false }) { close -> behind.forEach { SheetButton(it, seen, close) } }
}

@Composable
private fun SheetButton(button: ModButton, seen: ModSeen, after: () -> Unit) = ModAction(button, seen.place, seen.acting, seen.laid, ButtonStyle.Quiet, after = after) { enabled, run ->
    ActionRow(button.title, button.icon.ifEmpty { null }?.let(::modIcon), button.danger, enabled, run)
}

@Composable
private fun Vacant(feature: ModsFeature, mod: LiveMod, widget: ModWidget?, seen: ModSeen) {
    val link by feature.status.collectAsState()
    val icon = modIcon(widget?.icon ?: mod.icon)
    val view = seen.view
    when {
        view == null && seen.acting.away -> EmptyState(DuetIcons.link, link.label.asString(), stringResource(R.string.ui_page_back_when_connected))
        view == null && mod.trouble != null -> EmptyState(icon, mod.trouble!!)
        view == null -> Skeleton(listOf(0.9f, 0.7f, 0.8f), Modifier.padding(Space.l))
        view.problem != null -> EmptyState(icon, view.problem) { if (widget == null && !seen.acting.away) DuetButton(stringResource(R.string.mod_try_again), ButtonStyle.Secondary, true) { feature.afresh(seen.place) } }
        else -> EmptyState(icon, view.empty.ifEmpty { stringResource(R.string.mod_nothing) }) { view.buttons.firstOrNull { it.strong }?.let { ModAction(it, seen.place, seen.acting, seen.laid, ButtonStyle.Primary) } }
    }
}

@Composable
private fun LazyItemScope.moving() = if (Duet.reducedMotion) Modifier else Modifier.animateItem()

@Composable
private fun Rows(seen: ModSeen, rows: List<Laid>, list: LazyListState) {
    val blocks = remember(rows) { blocks(rows) }
    val atTop = Snapshot.withoutReadObservation { !list.canScrollBackward }
    DisposableEffect(blocks) {
        if (atTop) list.requestScrollToItem(0)
        onDispose { }
    }
    LazyColumn(Modifier.fillMaxSize(), list, PaddingValues(start = Space.l, end = Space.l, bottom = Space.xxl)) {
        if (seen.filters.isNotEmpty()) item("filters") { Filters(seen) }
        itemsIndexed(blocks, key = { _, block -> "row/${block.key}" }, contentType = { _, block -> block::class }) { index, block ->
            ModBlockView(block, seen.acting, seen.laid, moving().padding(top = if (index == 0 || block is ModBlock.Line && !block.first || blocks[index - 1].let { it is ModBlock.One && it.laid.row is HeadRow }) 0.dp else Space.s))
        }
    }
}

@Composable
private fun Filters(seen: ModSeen) = Column(Modifier.padding(bottom = Space.s)) {
    seen.filters.forEach { filter ->
        val values = listOf(null) + filter.choices.map { it.firstOrNull() }
        ChoiceRow(filter.title ?: filter.key, listOf(filter.all ?: stringResource(R.string.mod_all)) + filter.choices.map { it.last() }, values.indexOf(seen.filtered[filter.key]), true) { index ->
            values[index]?.let { seen.filtered[filter.key] = it } ?: seen.filtered.remove(filter.key)
        }
    }
}

@Composable
private fun Talk(feature: ModsFeature, seen: ModSeen, rows: List<Laid>, list: LazyListState) {
    val blocks = remember(rows) { blocks(rows).asReversed() }
    val earlier = seen.content?.earlier
    LaunchedEffect(earlier, seen.acting.away) {
        if (earlier == null || seen.acting.away) return@LaunchedEffect
        snapshotFlow { list.layoutInfo.let { (it.visibleItemsInfo.lastOrNull()?.index ?: 0) to it.totalItemsCount } }.first { (last, all) -> all > 0 && last >= all - LOAD_AHEAD }
        feature.earlier(seen.place, earlier)
    }
    LazyColumn(Modifier.fillMaxSize(), list, PaddingValues(Space.l), reverseLayout = true, verticalArrangement = Arrangement.Top) {
        item("end") { Spacer(Modifier.height(1.dp)) }
        items(seen.kept.asReversed(), key = { "kept/${it.once}" }, contentType = { KeptText::class }) { ModLeaving(it, seen.acting, moving().padding(top = Space.m)) }
        itemsIndexed(blocks, key = { _, block -> "row/${block.key}" }, contentType = { _, block -> if (block is ModBlock.One) block.laid.row::class else block::class }) { index, block ->
            val row = (block as? ModBlock.One)?.laid?.row as? WordsRow
            val above = blocks.getOrNull(index + 1)?.let { (it as? ModBlock.One)?.laid?.row }
            val gap = moving().padding(top = if (block is ModBlock.Line && !block.first || row != null && under(above, row)) Space.xs else Space.m)
            when {
                row?.mine == true -> ModMine(block.key, row.text, gap)
                row?.look == WordsLook.Quiet -> ModWords(row, gap, centred = blocks.getOrNull(index - 1).let { ((it as? ModBlock.One)?.laid?.row as? WordsRow)?.mine == true }, end = under(above, row) && (above as? WordsRow)?.mine == true)
                else -> ModBlockView(block, seen.acting, seen.laid, gap, plain = block is ModBlock.Line)
            }
        }
        if (earlier != null) item("earlier") { Skeleton(listOf(0.8f, 0.6f)) }
    }
    val scope = rememberCoroutineScope()
    val gone by remember(list) { derivedStateOf { list.firstVisibleItemIndex > 1 } }
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.BottomEnd) {
        Appear(gone, Modifier.padding(Space.l)) { IconAction(DuetIcons.arrowDown, stringResource(R.string.mod_latest), filled = true) { scope.launch { list.animateScrollToItem(0) } } }
    }
}

@Composable
private fun ModSheet(feature: ModsFeature, mod: LiveMod, first: String, dismiss: () -> Unit) {
    var stack by rememberSaveable { mutableStateOf(listOf(first)) }
    val place = remember(stack) { ModPlace(mod.id, with = DuetJson.parseToJsonElement(stack.last())) }
    key(place) {
        val seen = rememberSeen(feature, place, emptyList(), null) { with, _ -> stack = stack + with.toString() }
        Sheet(seen.view?.title?.ifEmpty { null } ?: mod.name, { if (stack.size > 1) stack = stack.dropLast(1) else dismiss() }) { close ->
            LaunchedEffect(place) { feature.closed.collect { if (it == place) close() } }
            seen.view?.note?.ifEmpty { null }?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) }
            if (seen.content == null || seen.view?.problem != null || seen.laid.isEmpty()) Vacant(feature, mod, null, seen) else blocks(seen.laid).forEach { key(it.key) { ModBlockView(it, seen.acting, seen.laid, plain = true) } }
            seen.kept.forEach { key(it.once) { ModLeaving(it, seen.acting) } }
            seen.view?.buttons?.forEach { SheetButton(it, seen) { } }
        }
    }
}

private val SPLIT_FROM = 720.dp
private val LIST_WIDTH = 360.dp
private val READING_WIDTH = 760.dp
private const val LOAD_AHEAD = 4
private const val BUTTONS = 3
