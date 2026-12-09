package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import android.content.Intent
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyGridItemScope
import androidx.compose.foundation.lazy.grid.LazyGridScope
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.State
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.Ongoing
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickState
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.BrandMark
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.ListRow
import com.projectgraphite.duet.ui.design.LocalConfirm
import com.projectgraphite.duet.ui.design.Motion
import com.projectgraphite.duet.ui.design.Reveal
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.animatedSize
import com.projectgraphite.duet.ui.design.motion
import com.projectgraphite.duet.ui.design.pressFeedback
import com.projectgraphite.duet.ui.design.ActionRow
import com.projectgraphite.duet.ui.design.CardRows
import com.projectgraphite.duet.ui.design.NeedRow
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Sheet
import com.projectgraphite.duet.ui.design.WIDE_MAX_WIDTH
import com.projectgraphite.duet.ui.design.balancedRowSize
import com.projectgraphite.duet.ui.design.fitColumns
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusLine
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame
import com.projectgraphite.duet.ui.design.toneColor

class QuickButton(val quick: Quick, val needsAccess: Boolean)

@Composable
fun HomeScreen(link: Link, resumeCount: Int, open: (String) -> Unit) {
    val context = LocalContext.current
    val status by link.status.collectAsState()
    val pc by link.connectedPc.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val captureRequest by link.capture.waiting.collectAsState()
    val disclosureWaiting by link.disclosure.waiting.collectAsState()
    val ongoing by link.ongoing.collectAsState(emptyList())
    val homes by link.homes.collectAsState(emptyList())
    val update by remember { context.feature<UpdatesFeature>() }.state.collectAsState()
    val layout = remember { DashboardLayout(context) }
    val order by layout.order.collectAsState()
    val hidden by layout.hidden.collectAsState()
    val needs = rememberNeeds(link, resumeCount, homes)
    var editing by rememberSaveable { mutableStateOf(false) }
    var finishing by rememberSaveable { mutableStateOf(false) }
    var feature by rememberSaveable { mutableStateOf<String?>(null) }
    val paired = pcs.isNotEmpty()
    val name = pc?.name ?: pcs.singleOrNull()?.name ?: stringResource(R.string.ui_your_pc_title)
    val running = ongoing.mapNotNull { item -> item.describe(name)?.let { it to item } }
    val quick = remember(homes, needs.missing) {
        homes.flatMap { home ->
            val missing = needs.pending(home.needs).any { !it.optional }
            home.quick.map { QuickButton(it, missing) }
        }
    }
    val featureWidgets = homes.flatMap(FeatureHome::widgets).associateBy(DashWidget::id)
    val setup = needs.wanted + needs.pending(needs.all).filter { !it.optional && !it.wanted }
    val titles = mapOf(QUICK to stringResource(R.string.home_quick_actions), RUNNING to stringResource(R.string.home_running_now), FEATURES_BLOCK to stringResource(R.string.home_features), SETUP to stringResource(R.string.home_finish_setting_up), SHORTCUTS to stringResource(R.string.home_shortcuts)) + featureWidgets.mapValues { it.value.title }
    val available = listOf(RUNNING, QUICK) + featureWidgets.keys + listOf(SHORTCUTS, FEATURES_BLOCK, SETUP)
    val shown = arranged(available, order, hidden).filter { id ->
        when (id) {
            RUNNING -> running.isNotEmpty()
            SETUP -> setup.isNotEmpty()
            QUICK -> quick.isNotEmpty()
            SHORTCUTS -> context.canOfferShortcuts()
            FEATURES_BLOCK -> FEATURES.any(link::offers)
            else -> true
        }
    }
    val cell = WIDGET_MIN * LocalDensity.current.fontScale.coerceAtMost(MAX_LAYOUT_SCALE)

    BoxWithConstraints(Modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        val columns = if (maxWidth < WIDGETS_FLOW_FROM) 1 else fitColumns(minOf(maxWidth, WIDE_MAX_WIDTH) - Space.l * 2, cell, Space.m, MAX_WIDGET_COLUMNS)
        LazyVerticalGrid(
            GridCells.Fixed(1),
            Modifier.widthIn(max = WIDE_MAX_WIDTH).fillMaxWidth().windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal + WindowInsetsSides.Bottom)),
            contentPadding = PaddingValues(start = Space.l, end = Space.l, top = WindowInsets.safeDrawing.asPaddingValues().calculateTopPadding(), bottom = Space.xl),
            horizontalArrangement = Arrangement.spacedBy(Space.m),
            verticalArrangement = Arrangement.spacedBy(Space.m),
        ) {
            wide("hero") { Hero(link, status, name, paired, needs, editing) { editing = it } }
            if (editing) {
                arrangeRows(arranged(available, order, emptySet()), hidden, titles, layout)
                return@LazyVerticalGrid
            }
            captureRequest?.let { request -> wide("capture") { WaitingCard(Waiting(request, HomeAction(stringResource(R.string.ui_allow)) { link.capture.allow() })) } }
            if (disclosureWaiting > 0) wide("disclosure") { WaitingCard(Waiting(stringResource(R.string.home_pc_asking_to_share), HomeAction(stringResource(R.string.home_read_and_agree)) { open(DISCLOSURE) })) }
            homes.mapNotNull(FeatureHome::waiting).forEach { waiting -> wide("waiting:${waiting.title}") { WaitingCard(waiting) } }
            update?.takeUnless { status.away }?.let { state -> wide("update") { UpdateRow(state, card = true) { open(ABOUT) } } }
            if (!paired) {
                wide("pair") { PairPrompt(needs) }
                return@LazyVerticalGrid
            }
            val halves = mutableListOf<DashWidget>()
            fun flush() {
                val perRow = balancedRowSize(halves.size, columns)
                halves.chunked(perRow).forEach { row -> wide("row:" + row.joinToString("+") { it.id }) { WidgetRow(row, perRow, open, itemMotion()) } }
                halves.clear()
            }
            shown.forEach { id ->
                val widget = featureWidgets[id]
                if (widget != null && columns > 1) {
                    halves += widget
                    return@forEach
                }
                flush()
                when (id) {
                    QUICK -> wide(id) { QuickActions(quick, status.state == LinkState.Connected, itemMotion()) }
                    FEATURES_BLOCK -> wide(id) {
                        Box(itemMotion()) {
                            FeatureList(link, homes, needs) { entry -> if (entry.pushed) open(FEATURE + entry.id) else feature = entry.id }
                        }
                    }
                    RUNNING -> wide(id) { RunningNow(link, running, itemMotion()) }
                    SHORTCUTS -> wide(id) { ShortcutsCard({ layout.show(SHORTCUTS, false) }, itemMotion()) }
                    SETUP -> wide(id) {
                        ListRow(DuetIcons.shield, pluralStringResource(R.plurals.home_things_to_finish, setup.size, setup.size), setup.joinToString(", ") { it.title }, itemMotion()) { finishing = true }
                    }
                    else -> widget?.let { shownWidget -> wide(id) { Box(itemMotion()) { shownWidget.content(open) } } }
                }
            }
            flush()
        }
        Column(Modifier.align(Alignment.TopCenter).fillMaxWidth()) {
            Box(Modifier.fillMaxWidth().height(WindowInsets.safeDrawing.asPaddingValues().calculateTopPadding()).background(Duet.colors.background))
            Box(Modifier.fillMaxWidth().height(Space.l).background(Brush.verticalGradient(listOf(Duet.colors.background, Color.Transparent))))
        }
    }
    FEATURES.firstOrNull { it.id == feature }?.let { entry ->
        Sheet(stringResource(entry.title), { feature = null }) { FeatureBody(link, homes, needs, entry, plain = true) }
    }
    if (finishing && setup.isNotEmpty()) {
        Sheet(stringResource(R.string.home_finish_setting_up), { finishing = false }) {
            CardRows(setup.map { need -> { NeedRow(need.title, need.why, false, false, needs.label(need)) { needs.answer(need) } } }, plain = true)
            needs.hint(setup)?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(top = Space.s)) }
        }
    }
}

@Composable
private fun WidgetRow(widgets: List<DashWidget>, columns: Int, open: (String) -> Unit, modifier: Modifier) {
    Row(modifier.fillMaxWidth().height(IntrinsicSize.Max), horizontalArrangement = Arrangement.spacedBy(Space.m)) {
        widgets.forEach { widget -> Box(Modifier.weight(1f).fillMaxHeight()) { widget.content(open) } }
        repeat(columns - widgets.size) { Spacer(Modifier.weight(1f)) }
    }
}

@Composable
private fun LazyGridItemScope.itemMotion(): Modifier = if (Duet.reducedMotion) Modifier else Modifier.animateItem()

private fun LazyGridScope.wide(key: String, content: @Composable LazyGridItemScope.() -> Unit) = item(key = key, span = { GridItemSpan(maxLineSpan) }, content = content)

private fun LazyGridScope.arrangeRows(all: List<String>, hidden: Set<String>, titles: Map<String, String>, layout: DashboardLayout) {
    wide("arrange-title") { Text(stringResource(R.string.home_arrange_hint), style = TypeScale.small, color = Duet.colors.textMuted) }
    all.forEachIndexed { index, id ->
        val title = titles[id] ?: return@forEachIndexed
        val shown = id !in hidden
        wide("arrange:$id") {
            Surface(color = if (shown) Duet.colors.surface else Color.Transparent, shape = Shapes.large, border = if (shown) null else BorderStroke(1.dp, Duet.colors.outlineStrong), modifier = itemMotion()) {
                Row(Modifier.fillMaxWidth().padding(start = Space.l, end = Space.xs, top = Space.xs, bottom = Space.xs), verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text(title, style = TypeScale.bodyStrong, color = if (shown) Duet.colors.text else Duet.colors.textMuted, maxLines = 2, overflow = TextOverflow.Ellipsis)
                        if (!shown) Text(stringResource(R.string.home_hidden), style = TypeScale.caption, color = Duet.colors.textMuted)
                    }
                    IconAction(DuetIcons.arrowUp, stringResource(R.string.home_move_up, title), enabled = index > 0) { layout.reorder(moved(all, id, -1)) }
                    IconAction(DuetIcons.arrowDown, stringResource(R.string.home_move_down, title), enabled = index < all.lastIndex) { layout.reorder(moved(all, id, 1)) }
                    IconAction(if (shown) DuetIcons.eye else DuetIcons.eyeOff, stringResource(if (shown) R.string.home_hide else R.string.home_show, title)) { layout.show(id, !shown) }
                }
            }
        }
    }
}

@Composable
private fun Hero(link: Link, status: LinkStatus, name: String, paired: Boolean, needs: Needs, editing: Boolean, setEditing: (Boolean) -> Unit) {
    var more by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxWidth().animatedSize(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Row(Modifier.fillMaxWidth().padding(top = Space.s).heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
            BrandMark()
            Spacer(Modifier.width(Space.m))
            when {
                editing -> Text(stringResource(R.string.home_arrange_home), style = TypeScale.title, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f).semantics { heading() })
                paired -> Column(Modifier.weight(1f)) {
                    Text(name, style = TypeScale.title, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.semantics { heading() })
                    StatusLine(status.label.asString(), toneColor(statusTone(status.state)))
                }
                else -> Text("Duet", style = TypeScale.title, modifier = Modifier.weight(1f))
            }
            when {
                !paired -> Unit
                editing -> DuetButton(stringResource(R.string.home_done), ButtonStyle.Quiet, true, compact = true) { setEditing(false) }
                else -> IconAction(DuetIcons.more, stringResource(R.string.home_more), onClick = { more = true })
            }
        }
        if (editing || !paired) return@Column
        Reveal(status.detail != null) { StatusText(status.detail?.asString().orEmpty(), TypeScale.small, Duet.colors.textMuted) }
        when {
            status.state == LinkState.CouldNotConnect && needs.nearbyMissing -> DuetButton(needs.longLabel(needs.nearby), ButtonStyle.Primary, true) { needs.answer(needs.nearby) }
            status.state == LinkState.Disconnected -> DuetButton(stringResource(R.string.home_connect), ButtonStyle.Primary, true) { link.connect() }
        }
    }
    if (more) {
        Sheet(stringResource(R.string.home_more), { more = false }) { close ->
            ActionRow(stringResource(R.string.home_arrange_home), DuetIcons.edit) {
                setEditing(true)
                close()
            }
            if (status.state != LinkState.Disconnected) {
                ActionRow(stringResource(R.string.home_disconnect), DuetIcons.power) {
                    link.disconnect()
                    close()
                }
            } else {
                ActionRow(stringResource(R.string.home_connect), DuetIcons.link) {
                    link.connect()
                    close()
                }
            }
        }
    }
}

@Composable
private fun PairPrompt(needs: Needs) {
    val context = LocalContext.current
    Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
        Text(stringResource(R.string.home_pair_with_pc), style = TypeScale.display, modifier = Modifier.semantics { heading() })
        if (needs.nearbyMissing) {
            Card(accent = Duet.colors.warning) {
                Text(stringResource(R.string.home_allow_nearby_first), style = TypeScale.headline)
                Text(needs.nearby.why, style = TypeScale.small, color = Duet.colors.textMuted)
                DuetButton(needs.longLabel(needs.nearby), ButtonStyle.Primary, true) { needs.answer(needs.nearby) }
            }
        }
        Card {
            listOf(stringResource(R.string.home_pair_step_open), stringResource(R.string.home_pair_step_choose, DeviceInfo.name(context)), stringResource(R.string.home_pair_step_check)).forEachIndexed { index, text ->
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.size(28.dp).background(Duet.colors.surfaceRaised, CircleShape), contentAlignment = Alignment.Center) { Text("${index + 1}", style = TypeScale.label) }
                    Spacer(Modifier.width(Space.m))
                    Text(text, style = TypeScale.body, modifier = Modifier.weight(1f))
                }
            }
        }
    }
}

@Composable
private fun QuickActions(buttons: List<QuickButton>, connected: Boolean, modifier: Modifier) {
    val confirm = LocalConfirm.current
    val measurer = rememberTextMeasurer()
    val density = LocalDensity.current
    val widest = remember(buttons, density) {
        buttons.flatMap { it.quick.label.split(' ') }.maxOfOrNull { measurer.measure(it, TypeScale.caption, maxLines = 1, softWrap = false).size.width } ?: 0
    }
    Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = modifier.fillMaxWidth()) {
        BoxWithConstraints(Modifier.padding(vertical = Space.l, horizontal = Space.s)) {
            val cell = with(density) { maxOf(QUICK_MIN, widest.toDp() + Space.m * 2) }
            val fit = fitColumns(maxWidth, cell, 0.dp, MAX_QUICK_COLUMNS)
            val rows = (buttons.size + fit - 1) / fit
            val columns = (buttons.size + rows - 1) / rows
            Column(verticalArrangement = Arrangement.spacedBy(Space.l)) {
                buttons.chunked(columns).forEach { row ->
                    Row(Modifier.fillMaxWidth()) {
                        row.forEach { button -> QuickAction(button, Modifier.weight(1f), confirm) }
                        repeat(columns - row.size) { Spacer(Modifier.weight(1f)) }
                    }
                }
                if (!connected) Text(stringResource(R.string.home_greyed_out), style = TypeScale.small, color = Duet.colors.textMuted, textAlign = TextAlign.Center, modifier = Modifier.fillMaxWidth().padding(horizontal = Space.s))
            }
        }
    }
}

@Composable
private fun QuickAction(button: QuickButton, modifier: Modifier, confirm: (String) -> Unit) {
    val quick = button.quick
    val colors = Duet.colors
    val haptics = LocalHapticFeedback.current
    val enabled = quick.unavailable == null
    val source = remember { MutableInteractionSource() }
    val on = quick.state == QuickState.On
    val busy = quick.state == QuickState.Busy
    val needsAccessText = stringResource(R.string.home_needs_access)
    val onText = stringResource(R.string.ui_on)
    val offText = stringResource(R.string.ui_off)
    val startingText = stringResource(R.string.home_starting)
    val fill by animateColorAsState(if (on) colors.accent else if (busy) colors.accentSoft else colors.surfaceRaised, motion(Motion.fast), label = "fill")
    Column(
        modifier
            .pressFeedback(source, Shapes.medium)
            .clip(Shapes.medium)
            .clickable(
                interactionSource = source,
                indication = null,
                role = Role.Button,
                onClick = {
                    if (enabled) {
                        haptics.performHapticFeedback(if (on) HapticFeedbackType.ToggleOff else HapticFeedbackType.ToggleOn)
                        quick.run()
                    } else {
                        confirm(quick.unavailable.orEmpty())
                    }
                },
            )
            .semantics {
                contentDescription = quick.label
                stateDescription = when {
                    button.needsAccess -> needsAccessText
                    on -> onText
                    busy -> startingText
                    !enabled -> quick.unavailable.orEmpty()
                    else -> offText
                }
            }
            .padding(horizontal = Space.xs, vertical = Space.xs),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(Space.s),
    ) {
        Box(
            Modifier
                .size(44.dp)
                .alpha(if (enabled || on) 1f else DISABLED_ALPHA)
                .background(fill, CircleShape),
            contentAlignment = Alignment.Center,
        ) {
            DuetIcon(quick.icon, null, tint = if (on) colors.onAccent else if (busy) colors.textMuted else colors.text)
            if (button.needsAccess) Box(Modifier.align(Alignment.TopEnd).size(12.dp).border(2.dp, colors.surface, CircleShape).padding(2.dp).background(colors.warning, CircleShape))
        }
        Text(quick.label, style = TypeScale.caption, color = if (enabled || on) colors.text else colors.textMuted, textAlign = TextAlign.Center, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
private fun RunningNow(link: Link, running: List<Pair<String, Ongoing>>, modifier: Modifier) {
    WidgetFrame(stringResource(R.string.home_running_now), DuetIcons.power, modifier, onOpen = null) {
        running.forEach { (text, ongoing) ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(8.dp).background(Duet.colors.positive, CircleShape))
                Spacer(Modifier.width(Space.m))
                Text(text, style = TypeScale.body, modifier = Modifier.weight(1f))
                DuetButton(stringResource(R.string.home_stop), ButtonStyle.Secondary, true, compact = true, description = ongoing.stopLabel) { link.perform(Intent(ongoing.stopAction)) }
            }
        }
    }
}

@Composable
private fun WaitingCard(waiting: Waiting) {
    Card(accent = Duet.colors.warning) {
        StatusLine(stringResource(R.string.home_waiting_for_you), Duet.colors.warning)
        Text(waiting.title, style = TypeScale.headline, modifier = Modifier.semantics { heading() })
        ActionButton(waiting.action, ButtonStyle.Primary)
    }
}

fun statusTone(state: LinkState) = when (state) {
    LinkState.Connected -> Tone.Live
    LinkState.Waiting, LinkState.Connecting, LinkState.Pairing, LinkState.Reconnecting -> Tone.Waiting
    LinkState.CouldNotConnect -> Tone.Trouble
    LinkState.NotPaired, LinkState.Disconnected, LinkState.Stopped -> Tone.Calm
}

private const val QUICK = "quick"
private const val FEATURES_BLOCK = "features"
private const val RUNNING = "running"
private const val SETUP = "setup"
private const val SHORTCUTS = "shortcuts"
private const val MAX_QUICK_COLUMNS = 8
private const val MAX_WIDGET_COLUMNS = 3
private const val MAX_LAYOUT_SCALE = 1.6f
private const val DISABLED_ALPHA = 0.45f
private val QUICK_MIN = 76.dp
private val WIDGET_MIN = 280.dp
private val WIDGETS_FLOW_FROM = 600.dp
