package com.projectgraphite.duet.ui

import android.content.Intent
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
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
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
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
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature
import com.projectgraphite.duet.ui.design.ActionButton
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Card
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.LocalConfirm
import com.projectgraphite.duet.ui.design.NavCard
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusBadge
import com.projectgraphite.duet.ui.design.TypeScale
import com.projectgraphite.duet.ui.design.WidgetFrame
import com.projectgraphite.duet.ui.design.toneColor

class QuickButton(val quick: Quick, val module: String?, val needsAccess: Boolean)

@Composable
fun HomeScreen(link: Link, resumeCount: Int, open: (String) -> Unit) {
    val context = LocalContext.current
    val status by link.status.collectAsState()
    val pc by link.connectedPc.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val overBluetooth by link.connectedOverBluetooth.collectAsState()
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
    val paired = pcs.isNotEmpty()
    val name = pc?.name ?: pcs.singleOrNull()?.name ?: "Your PC"
    val running = ongoing.mapNotNull { item -> item.describe(name)?.let { it to item } }
    val quick = remember(homes, needs.missing) {
        link.features.zip(homes).flatMap { (feature, home) ->
            val missing = needs.pending(home.needs).any { !it.optional }
            home.quick.map { QuickButton(it, feature.module?.id, missing) }
        }
    }
    val featureWidgets = homes.flatMap(FeatureHome::widgets).associateBy(DashWidget::id)
    val setup = needs.pending(needs.all).filter { !it.optional && !it.wanted }
    val titles = mapOf(QUICK to "Quick actions", RUNNING to "Running now", SETUP to "Finish setting up") + featureWidgets.mapValues { it.value.title }
    val available = listOf(RUNNING, QUICK) + featureWidgets.keys + SETUP
    val shown = arranged(available, order, hidden).filter { id ->
        when (id) {
            RUNNING -> running.isNotEmpty()
            SETUP -> setup.isNotEmpty()
            QUICK -> quick.isNotEmpty()
            else -> true
        }
    }

    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        LazyVerticalGrid(
            GridCells.Fixed(2),
            Modifier.widthIn(max = 720.dp).fillMaxWidth().safeDrawingPadding(),
            contentPadding = PaddingValues(start = Space.l, end = Space.l, bottom = Space.xl),
            horizontalArrangement = Arrangement.spacedBy(Space.m),
            verticalArrangement = Arrangement.spacedBy(Space.m),
        ) {
            wide("hero") { Hero(link, status, name, paired, overBluetooth, running.map { it.second }, needs, editing) { editing = !editing } }
            if (editing) {
                arrangeRows(arranged(available, order, emptySet()), hidden, titles, layout)
                return@LazyVerticalGrid
            }
            captureRequest?.let { request -> wide("capture") { WaitingCard(Waiting(request, HomeAction("Allow") { link.capture.allow() })) } }
            if (disclosureWaiting > 0) wide("disclosure") { WaitingCard(Waiting("Your PC is asking to share", HomeAction("Read and agree") { open(DISCLOSURE) })) }
            homes.mapNotNull(FeatureHome::waiting).forEach { waiting -> wide("waiting:${waiting.title}") { WaitingCard(waiting) } }
            needs.wanted.forEach { need ->
                wide("want:${need.title}") {
                    Card(accent = Duet.colors.warning) {
                        Text(need.title, style = TypeScale.headline)
                        Text(need.why, style = TypeScale.small, color = Duet.colors.textMuted)
                        DuetButton(if (needs.denied(need)) "Open settings" else "Allow", ButtonStyle.Primary, true) { needs.answer(need) }
                    }
                }
            }
            update?.let { state -> wide("update") { UpdateRow(state, card = true) { open(ABOUT) } } }
            if (!paired) return@LazyVerticalGrid
            shown.forEach { id ->
                when (id) {
                    QUICK -> wide(id) { QuickActions(quick, Modifier.animateItem(), open) }
                    RUNNING -> wide(id) { RunningNow(link, running, Modifier.animateItem()) }
                    SETUP -> wide(id) {
                        WidgetFrame("Finish setting up", DuetIcons.shield, Modifier.animateItem(), onOpen = { open(SETTINGS) }) {
                            setup.take(SETUP_SHOWN).forEach { need ->
                                Row(verticalAlignment = Alignment.CenterVertically) {
                                    Column(Modifier.weight(1f)) {
                                        Text(need.title, style = TypeScale.bodyStrong)
                                        Text(need.why, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 2, overflow = TextOverflow.Ellipsis)
                                    }
                                    DuetButton(needs.label(need), ButtonStyle.Quiet, true, compact = true, description = "${needs.label(need)}: ${need.title}") { needs.answer(need) }
                                }
                            }
                            if (setup.size > SETUP_SHOWN) Text("${setup.size - SETUP_SHOWN} more in Settings", style = TypeScale.small, color = Duet.colors.textMuted)
                        }
                    }
                    else -> featureWidgets[id]?.let { widget ->
                        val content: @Composable LazyGridItemScope.() -> Unit = { Box(Modifier.animateItem()) { widget.content(open) } }
                        if (widget.wide) wide(id, content) else item(key = id, content = content)
                    }
                }
            }
        }
    }
}

private fun LazyGridScope.wide(key: String, content: @Composable LazyGridItemScope.() -> Unit) = item(key = key, span = { GridItemSpan(maxLineSpan) }, content = content)

private fun LazyGridScope.arrangeRows(all: List<String>, hidden: Set<String>, titles: Map<String, String>, layout: DashboardLayout) {
    wide("arrange-title") { Text("Show, hide and order the widgets on your dashboard.", style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(horizontal = Space.xs)) }
    all.forEachIndexed { index, id ->
        val title = titles[id] ?: return@forEachIndexed
        val shown = id !in hidden
        wide("arrange:$id") {
            Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = Modifier.animateItem()) {
                Row(Modifier.fillMaxWidth().padding(start = Space.l, end = Space.xs, top = Space.xs, bottom = Space.xs), verticalAlignment = Alignment.CenterVertically) {
                    Text(title, style = TypeScale.bodyStrong, color = if (shown) Duet.colors.text else Duet.colors.textFaint, modifier = Modifier.weight(1f))
                    IconAction(DuetIcons.arrowUp, "Move $title up", enabled = index > 0) { layout.reorder(moved(all, id, -1)) }
                    IconAction(DuetIcons.arrowDown, "Move $title down", enabled = index < all.lastIndex) { layout.reorder(moved(all, id, 1)) }
                    IconAction(if (shown) DuetIcons.eye else DuetIcons.eyeOff, if (shown) "Hide $title" else "Show $title") { layout.show(id, !shown) }
                }
            }
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Hero(link: Link, status: LinkStatus, name: String, paired: Boolean, overBluetooth: Boolean, running: List<Ongoing>, needs: Needs, editing: Boolean, toggleEditing: () -> Unit) {
    val context = LocalContext.current
    val connected = status.state == LinkState.Connected
    Column(Modifier.fillMaxWidth().padding(top = Space.s, bottom = Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
        Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
            Image(painterResource(R.drawable.ic_duet_mark), contentDescription = null, modifier = Modifier.size(28.dp))
            Spacer(Modifier.width(Space.s))
            Text("Duet", style = TypeScale.label, color = Duet.colors.textMuted, modifier = Modifier.weight(1f))
            if (paired) IconAction(if (editing) DuetIcons.check else DuetIcons.edit, if (editing) "Done arranging" else "Arrange the dashboard", onClick = toggleEditing)
        }
        Text(if (paired) name else "Pair with your PC", style = TypeScale.display, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.semantics { heading() })
        if (!paired) {
            Text("Open Duet on your PC and choose “${DeviceInfo.name(context)}”, then check the code matches.", style = TypeScale.body, color = Duet.colors.textMuted)
            if (needs.nearbyMissing) DuetButton(needs.label(needs.nearby), ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { needs.answer(needs.nearby) }
            return@Column
        }
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(8.dp).background(toneColor(statusTone(status.state)), CircleShape))
            Spacer(Modifier.width(Space.s))
            Text(status.label, style = TypeScale.body, color = toneColor(statusTone(status.state)), modifier = Modifier.weight(1f))
            when (status.state) {
                LinkState.Connected -> DuetButton("Disconnect", ButtonStyle.Quiet, true, compact = true) { link.disconnect() }
                LinkState.Disconnected -> DuetButton("Connect", ButtonStyle.Primary, true, compact = true) { link.connect() }
                else -> Unit
            }
        }
        status.detail?.let { Text(it, style = TypeScale.small, color = Duet.colors.textMuted) }
        if (status.state == LinkState.CouldNotConnect && needs.nearbyMissing) DuetButton(needs.label(needs.nearby), ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { needs.answer(needs.nearby) }
        if (connected) {
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                Chip(if (overBluetooth) DuetIcons.bluetooth else DuetIcons.wifi, if (overBluetooth) "Bluetooth" else "Wi-Fi", false)
                running.forEach { item -> Chip(null, item.stopLabel.removePrefix("Stop ").replaceFirstChar(Char::uppercase), true) }
            }
        }
    }
}

@Composable
private fun Chip(icon: ImageVector?, label: String, live: Boolean) {
    Row(
        Modifier.clip(CircleShape).background(if (live) Duet.colors.accent2Soft else Duet.colors.surfaceRaised).padding(horizontal = Space.m, vertical = Space.xs),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) DuetIcon(icon, tint = Duet.colors.textMuted, size = 16.dp) else Box(Modifier.size(6.dp).background(Duet.colors.accent2, CircleShape))
        Spacer(Modifier.width(Space.xs))
        Text(label, style = TypeScale.label, color = if (live) Duet.colors.accent2 else Duet.colors.textMuted)
    }
}

@Composable
private fun QuickActions(buttons: List<QuickButton>, modifier: Modifier, open: (String) -> Unit) {
    val confirm = LocalConfirm.current
    Surface(color = Duet.colors.surface, shape = Shapes.large, modifier = modifier.fillMaxWidth()) {
        Column(Modifier.padding(vertical = Space.l, horizontal = Space.s), verticalArrangement = Arrangement.spacedBy(Space.l)) {
            buttons.chunked(PER_ROW).forEach { row ->
                Row(Modifier.fillMaxWidth()) {
                    row.forEach { button -> QuickAction(button, Modifier.weight(1f), confirm, open) }
                    repeat(PER_ROW - row.size) { Spacer(Modifier.weight(1f)) }
                }
            }
        }
    }
}

@Composable
private fun QuickAction(button: QuickButton, modifier: Modifier, confirm: (String) -> Unit, open: (String) -> Unit) {
    val quick = button.quick
    val colors = Duet.colors
    val enabled = quick.unavailable == null
    val on = quick.state == QuickState.On
    val busy = quick.state == QuickState.Busy
    Column(
        modifier
            .clip(Shapes.medium)
            .combinedClickable(
                role = Role.Button,
                onLongClickLabel = "Open",
                onLongClick = button.module?.let { id -> { open(MODULE + id) } },
                onClick = { if (enabled) quick.run() else confirm(quick.unavailable.orEmpty()) },
            )
            .semantics {
                contentDescription = quick.label
                stateDescription = when {
                    button.needsAccess -> "Needs access"
                    on -> "On"
                    busy -> "Starting"
                    !enabled -> quick.unavailable.orEmpty()
                    else -> "Off"
                }
            }
            .padding(vertical = Space.xs),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(Space.s),
    ) {
        Box(
            Modifier
                .size(56.dp)
                .alpha(if (enabled || on) 1f else 0.45f)
                .background(if (on) colors.accent else if (busy) colors.accentSoft else colors.surfaceRaised, CircleShape)
                .then(if (button.needsAccess) Modifier.border(2.dp, colors.warning, CircleShape) else Modifier),
            contentAlignment = Alignment.Center,
        ) {
            DuetIcon(quick.icon, tint = if (on) colors.onAccent else if (busy) colors.accent else colors.text)
        }
        Text(quick.label, style = TypeScale.caption, color = if (enabled || on) colors.text else colors.textFaint, textAlign = TextAlign.Center, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
}

@Composable
private fun RunningNow(link: Link, running: List<Pair<String, Ongoing>>, modifier: Modifier) {
    WidgetFrame("Running now", DuetIcons.power, modifier, onOpen = null) {
        running.forEach { (text, ongoing) ->
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(8.dp).background(Duet.colors.positive, CircleShape))
                Spacer(Modifier.width(Space.m))
                Text(text, style = TypeScale.body, modifier = Modifier.weight(1f))
                ActionButton(HomeAction(ongoing.stopLabel, done = "Stopped") { link.perform(Intent(ongoing.stopAction)) }, ButtonStyle.Secondary, compact = true)
            }
        }
    }
}

@Composable
private fun WaitingCard(waiting: Waiting) {
    Card(accent = Duet.colors.warning) {
        StatusBadge("Waiting for you", Duet.colors.warning)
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
private const val RUNNING = "running"
private const val SETUP = "setup"
private const val PER_ROW = 4
private const val SETUP_SHOWN = 3
