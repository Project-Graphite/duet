package com.projectgraphite.duet.feature.mods

import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Stable
import androidx.compose.runtime.State
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshots.SnapshotStateMap
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size as Extent
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.ui.design.*
import kotlinx.coroutines.delay
import kotlinx.serialization.json.JsonElement

@Stable
internal class ModActing(
    val feature: ModsFeature, val away: Boolean, val alive: Boolean, val picks: SnapshotStateMap<String, List<String>>, val now: State<Long>,
    val asking: State<Set<Pair<ModPlace, JsonElement>>>, val selected: JsonElement?, val unfold: (ModPlace) -> Unit, val unfolded: Set<ModPlace>,
    val open: (JsonElement, ModButton?) -> Unit,
) {
    fun chosen(rows: List<Laid>) = rows.mapNotNull { it.row as? ChooseRow }.associate { it.group to picks(it) }.filterValues { it.isNotEmpty() }.ifEmpty { null }

    fun picks(row: ChooseRow) = picks[row.group] ?: row.chosen
}

@Composable
internal fun rememberNow() = produceState(System.currentTimeMillis()) {
    while (true) {
        delay(NOW_MILLIS)
        value = System.currentTimeMillis()
    }
}

internal fun ago(at: Long, now: Long): UiText {
    val seconds = ((now - at) / 1000).coerceAtLeast(0)
    return when {
        seconds < 60 -> UiText(R.string.mod_ago_now)
        seconds < 3_600 -> UiText(R.string.mod_ago_minutes, listOf(seconds / 60))
        seconds < 86_400 -> UiText(R.string.mod_ago_hours, listOf(seconds / 3_600))
        else -> UiText(R.string.mod_ago_days, listOf(seconds / 86_400))
    }
}

@Composable
private fun ink(tone: ModTone) = when (tone) {
    ModTone.Plain, ModTone.Accent -> Duet.colors.text
    ModTone.Good -> Duet.colors.positive
    ModTone.Danger -> Duet.colors.danger
    ModTone.Muted -> Duet.colors.textMuted
}

@Composable
internal fun ModAction(button: ModButton, place: ModPlace, acting: ModActing, around: List<Laid>, style: ButtonStyle, modifier: Modifier = Modifier, compact: Boolean = false, after: () -> Unit = { }, face: (@Composable (enabled: Boolean, run: () -> Unit) -> Unit)? = null) {
    val haptics = LocalHapticFeedback.current
    var confirming by rememberSaveable(button.confirm, button.press?.toString()) { mutableStateOf(false) }
    val enabled = if (button.press != null) !acting.away && (place to button.press) !in acting.asking.value else button.open != null
    val run = {
        haptics.performHapticFeedback(if (button.danger) HapticFeedbackType.Reject else HapticFeedbackType.Confirm)
        if (button.press != null) acting.feature.press(place, button.press, chosen = acting.chosen(around.filter { it.place == place })) else acting.open(button.open!!, button)
        after()
    }
    val tapped = { if (button.confirm != null) confirming = true else run() }
    if (face != null && !button.hold) face(enabled, tapped)
    else DuetButton(button.title, style, enabled, modifier, compact, button.icon.takeIf { it.isNotEmpty() }?.let(::modIcon), hold = button.hold, onClick = tapped)
    if (confirming) ConfirmDialog(button.confirm!!, null, button.title, { confirming = false }) {
        confirming = false
        run()
    }
}

@Composable
internal fun ModButtons(buttons: List<ModButton>, place: ModPlace, acting: ModActing, around: List<Laid>, modifier: Modifier = Modifier) {
    val (behind, front) = if (buttons.size > 2) buttons.partition { it.danger } else emptyList<ModButton>() to buttons
    var more by rememberSaveable { mutableStateOf(false) }
    val style = { button: ModButton -> if (button.strong) ButtonStyle.Primary else if (button.danger) ButtonStyle.Danger else ButtonStyle.Secondary }
    Row(modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Space.s), verticalAlignment = Alignment.CenterVertically) {
        if (front.size > FITTING) Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(Space.s)) { front.forEach { ModAction(it, place, acting, around, style(it), Modifier.fillMaxWidth()) } }
        else front.forEach { ModAction(it, place, acting, around, style(it), Modifier.weight(1f)) }
        if (behind.isNotEmpty()) IconAction(DuetIcons.more, stringResource(R.string.mod_more), tint = Duet.colors.textMuted) { more = true }
    }
    if (more) Sheet(stringResource(R.string.mod_more), { more = false }) { close ->
        behind.forEach { button ->
            ModAction(button, place, acting, around, ButtonStyle.Danger, after = close) { enabled, run -> ActionRow(button.title, danger = true, enabled = enabled, onClick = run) }
        }
    }
}

@Composable
private fun Bar(share: Float, mark: Float?, colour: Color) {
    val shown by animateFloatAsState(share, motion(Motion.slow), label = "share")
    val tick = Duet.colors.textMuted
    Box(
        Modifier.fillMaxWidth().height(4.dp).background(Duet.colors.surfaceOverlay, CircleShape).drawBehind {
            val at = { value: Float -> if (layoutDirection == LayoutDirection.Rtl) size.width * (1 - value) else size.width * value }
            drawRoundRect(colour, Offset(if (layoutDirection == LayoutDirection.Rtl) at(shown) else 0f, 0f), Extent(size.width * shown, size.height), CornerRadius(size.height / 2))
            mark?.let { drawRect(tick, Offset(at(it) - 1.dp.toPx(), -2.dp.toPx()), Extent(2.dp.toPx(), size.height + 4.dp.toPx())) }
        },
    )
}

@Composable
private fun At(at: Long, now: State<Long>) = Text(ago(at, now.value).asString(), style = TypeScale.caption, color = Duet.colors.textFaint)

@Composable
private fun Glyph(row: LineRow, alive: Boolean, colour: Color = ink(row.tone)) {
    if (row.icon.isEmpty()) return
    val pulse = if (!alive || row.tone != ModTone.Accent || Duet.reducedMotion) null else rememberInfiniteTransition(label = "alive").animateFloat(PULSE_LOW, 1f, infiniteRepeatable(tween(PULSE_MILLIS), RepeatMode.Reverse), label = "pulse")
    DuetIcon(modIcon(row.icon), null, Modifier.graphicsLayer { alpha = pulse?.value ?: 1f }, colour, Size.iconSmall)
}

@Composable
internal fun ModLine(laid: Laid, acting: ModActing, around: List<Laid>, modifier: Modifier = Modifier) {
    val row = laid.row as LineRow
    val unfolds = laid.unfolds
    if (unfolds != null) return Unfolding(row, unfolds, acting, modifier)
    val busy = row.press != null && (laid.place to row.press) in acting.asking.value
    val tap: (() -> Unit)? = when {
        row.open != null -> { { acting.open(row.open, null) } }
        row.press != null && !acting.away && !busy -> { { acting.feature.press(laid.place, row.press) } }
        else -> null
    }
    val single = row.buttons.singleOrNull()
    val chosen = row.open != null && row.open == acting.selected
    val colours = Duet.colors
    Column(modifier.fillMaxWidth().then(if (chosen) Modifier.semantics { selected = true } else Modifier)) {
        Row(
            Modifier.fillMaxWidth().heightIn(min = if (row.open != null || row.press != null || row.buttons.isNotEmpty()) Size.touch else LINE_MIN)
                .then(if (tap != null) Modifier.tapRow(Modifier.background(if (chosen) colours.accentSoft else Color.Transparent).clickable(role = Role.Button, onClick = tap)) else Modifier.semantics(mergeDescendants = true) { }),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m),
        ) {
            Glyph(row, acting.alive)
            Column(Modifier.weight(1f).padding(vertical = if (row.bar != null) Space.s else Space.xs), verticalArrangement = Arrangement.spacedBy(if (row.bar != null) Space.s else Space.xxs)) {
                val fact = row.sub.isEmpty() && row.icon.isEmpty() && row.bar == null && row.value.isNotEmpty() && tap == null
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                    Text(
                        row.title, Modifier.weight(1f),
                        color = if (fact || row.tone == ModTone.Muted) colours.textMuted else if (row.tone == ModTone.Danger && row.bar == null) colours.danger else colours.text,
                        style = if (tap != null || row.bar != null || row.sub.isNotEmpty()) TypeScale.bodyStrong else if (fact || row.icon.isNotEmpty()) TypeScale.small else TypeScale.body,
                        maxLines = if (row.sub.isEmpty()) 3 else 2, overflow = TextOverflow.Ellipsis,
                    )
                    if (row.value.isNotEmpty()) StatusText(row.value, if (row.bar != null) TypeScale.bodyStrong else TypeScale.body, if (row.bar != null && row.tone == ModTone.Danger) colours.danger else colours.text)
                    if (row.note.isNotEmpty()) Text(row.note, style = TypeScale.caption, color = colours.textFaint)
                    row.at?.let { At(it, acting.now) }
                }
                if (row.sub.isNotEmpty() && row.bar == null) StatusText(row.sub, TypeScale.small, colours.textMuted, maxLines = 2)
                row.bar?.let { Bar(it, row.mark, ink(row.tone)) }
                if (row.sub.isNotEmpty() && row.bar != null) StatusText(row.sub, TypeScale.caption, colours.textFaint, maxLines = 1)
            }
            single?.let { ModAction(it, laid.place, acting, around, if (it.danger) ButtonStyle.Danger else ButtonStyle.Secondary, compact = true) }
            if (row.open != null && row.icon.isEmpty() && row.at == null) Chevron(forwardChevronDegrees())
        }
        if (single == null && row.buttons.isNotEmpty()) ModButtons(row.buttons, laid.place, acting, around, Modifier.padding(vertical = Space.xs))
    }
}

@Composable
private fun Unfolding(row: LineRow, unfolds: ModPlace, acting: ModActing, modifier: Modifier) {
    val open = unfolds in acting.unfolded
    val state = stringResource(if (open) R.string.ui_expanded else R.string.ui_collapsed)
    Row(
        modifier.fillMaxWidth().heightIn(min = Size.touch).tapRow(Modifier.clickable(role = Role.Button) { acting.unfold(unfolds) }).semantics { stateDescription = state },
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s),
    ) {
        Glyph(row, false)
        Text(row.title, style = TypeScale.label, color = ink(row.tone))
        Text(if (open) "" else row.sub, Modifier.weight(1f), Duet.colors.textFaint, style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis)
        row.at?.let { At(it, acting.now) }
        Chevron(if (open) 180f else 0f)
    }
}

@Composable
internal fun ModWords(row: WordsRow, modifier: Modifier = Modifier, centred: Boolean = false, end: Boolean = false, inside: Boolean = false) {
    val colours = Duet.colors
    when (row.look) {
        WordsLook.Quiet -> Text(row.text, modifier.fillMaxWidth(), colours.textMuted, style = if (centred || end) TypeScale.caption else TypeScale.small, textAlign = if (centred) TextAlign.Center else if (end) TextAlign.End else null)
        WordsLook.Plain -> SelectionContainer(modifier.fillMaxWidth()) { Text(row.text, style = TypeScale.body) }
        WordsLook.Markdown -> SelectionContainer(modifier.fillMaxWidth()) { Markdown(row.pieces, links = true) }
        WordsLook.Code, WordsLook.Diff -> Surface(color = if (inside) colours.background else colours.surfaceRaised, contentColor = colours.text, shape = Shapes.small, modifier = modifier.fillMaxWidth()) {
            SelectionContainer(Modifier.padding(Space.m)) { if (row.look == WordsLook.Code) Text(row.text, style = TypeScale.mono) else Text(rememberDiff(row.text), style = TypeScale.mono) }
        }
    }
}

@Composable
private fun rememberDiff(text: String) = Duet.colors.let { colours ->
    remember(text, colours) {
        buildAnnotatedString {
            text.lines().forEachIndexed { index, line ->
                if (index > 0) append('\n')
                withStyle(SpanStyle(if (line.startsWith("+")) colours.positive else if (line.startsWith("-")) colours.danger else if (line.startsWith("@@")) colours.textFaint else colours.text)) { append(line) }
            }
        }
    }
}

@Composable
private fun ModNumbers(row: NumbersRow) = EvenGrid(row.numbers, NUMBER_MIN, Space.l) { (name, value), modifier ->
    Column(modifier.semantics(mergeDescendants = true) { }) {
        StatusText(value, TypeScale.headline, Duet.colors.text)
        Text(name, style = TypeScale.caption, color = Duet.colors.textMuted)
    }
}

@Composable
private fun ModBars(row: BarsRow, acting: ModActing) = Column(verticalArrangement = Arrangement.spacedBy(Space.s)) {
    val most = remember(row) { row.bars.maxOfOrNull { it.value }?.coerceAtLeast(1f) ?: 1f }
    row.bars.forEach { bar ->
        Column(
            Modifier.fillMaxWidth().then(if (bar.open != null) Modifier.tapRow(Modifier.clickable(role = Role.Button) { acting.open(bar.open, null) }) else Modifier.semantics(mergeDescendants = true) { }).padding(vertical = Space.xs),
            verticalArrangement = Arrangement.spacedBy(Space.xs),
        ) {
            Row(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                Text(bar.name, Modifier.weight(1f), style = TypeScale.small, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(bar.said, style = TypeScale.small, color = Duet.colors.textMuted)
            }
            Bar((bar.value / most).coerceIn(0f, 1f), null, Duet.colors.text)
        }
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun ModChoose(row: ChooseRow, acting: ModActing) {
    val chosen = acting.picks(row)
    val pick = { id: String, on: Boolean ->
        acting.picks[row.group] = if (!row.many) listOf(id) else if (on) chosen + id else chosen - id
    }
    Column(verticalArrangement = Arrangement.spacedBy(Space.s)) {
        if (!row.many && row.from.any { it.sub.isNotEmpty() }) {
            Column(Modifier.selectableGroup()) { row.from.forEach { one -> RadioRow(one.title, one.id in chosen, detail = one.sub.ifEmpty { null }) { pick(one.id, true) } } }
        } else {
            val yes = stringResource(R.string.mod_chosen)
            val no = stringResource(R.string.mod_not_chosen)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                row.from.forEach { one ->
                    val picked = one.id in chosen
                    Column(
                        Modifier
                            .heightIn(min = Size.touch)
                            .clip(CHIP)
                            .background(if (picked) Duet.colors.text else Color.Transparent)
                            .border(1.dp, if (picked) Duet.colors.text else Duet.colors.outline, CHIP)
                            .toggleable(picked, role = if (row.many) Role.Checkbox else Role.RadioButton) { pick(one.id, it) }
                            .semantics { stateDescription = if (picked) yes else no }
                            .padding(horizontal = Space.l, vertical = Space.m),
                        verticalArrangement = Arrangement.Center,
                    ) {
                        Text(rememberInline(one.title), style = TypeScale.small, fontWeight = FontWeight.Medium, color = if (picked) Duet.colors.background else Duet.colors.text)
                        if (one.sub.isNotEmpty()) Text(one.sub, style = TypeScale.caption, color = if (picked) Duet.colors.background else Duet.colors.textMuted)
                    }
                }
            }
        }
        if (row.own) {
            val own = chosen.firstOrNull { id -> row.from.none { it.id == id } }.orEmpty()
            val hint = stringResource(R.string.mod_own_answer)
            BasicTextField(
                own, { text -> acting.picks[row.group] = (if (row.many) chosen.filter { id -> row.from.any { it.id == id } } else emptyList()) + listOf(text).filter { it.isNotEmpty() } },
                Modifier.fillMaxWidth().heightIn(min = Size.touch).border(1.dp, Duet.colors.outline, Shapes.medium).padding(horizontal = Space.l, vertical = 13.dp).semantics { contentDescription = hint },
                textStyle = TypeScale.body.copy(color = Duet.colors.text), cursorBrush = SolidColor(Duet.colors.text),
            ) { field ->
                if (own.isEmpty()) Text(hint, style = TypeScale.body, color = Duet.colors.textFaint)
                field()
            }
        }
    }
}

@Composable
private fun ModAsk(ask: ModBlock.Ask, acting: ModActing, modifier: Modifier) {
    val head = ask.head.row as LineRow
    val foot = ask.foot.row as LineRow
    Surface(color = Duet.colors.surface, shape = Shapes.large, border = BorderStroke(1.dp, Duet.colors.warning.copy(alpha = ASK_BORDER)), modifier = modifier.fillMaxWidth()) {
        Column(Modifier.animatedSize().padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            Row(
                Modifier.fillMaxWidth().then(if (head.open != null) Modifier.tapRow(Modifier.clickable(role = Role.Button) { acting.open(head.open, null) }) else Modifier),
                verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.m),
            ) {
                Glyph(head, false, Duet.colors.warning)
                Column(Modifier.weight(1f)) {
                    Text(head.title, Modifier.semantics { heading() }, style = TypeScale.bodyStrong)
                    if (head.sub.isNotEmpty()) Text(head.sub, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis)
                }
                head.at?.let { At(it, acting.now) }
            }
            ask.body.forEach { ModInside(it, acting, ask.body) }
            Column(verticalArrangement = Arrangement.spacedBy(Space.s)) {
                Text(foot.title, style = TypeScale.small, color = Duet.colors.textMuted)
                ModButtons(foot.buttons, ask.foot.place, acting, ask.body)
            }
        }
    }
}

@Composable
private fun ModInside(laid: Laid, acting: ModActing, around: List<Laid>) {
    when (val row = laid.row) {
        is HeadRow -> SectionTitle(row.head, row.note.ifEmpty { null })
        is LineRow -> ModLine(laid, acting, around)
        is WordsRow -> ModWords(row, inside = true)
        is NumbersRow -> ModNumbers(row)
        is BarsRow -> ModBars(row, acting)
        is ChooseRow -> ModChoose(row, acting)
        is WriteRow -> ModWrite(laid, row, acting, around, emptyList())
    }
}

@Composable
internal fun ModBlockView(block: ModBlock, acting: ModActing, around: List<Laid>, modifier: Modifier = Modifier, plain: Boolean = false) {
    val inset = if (plain) 0.dp else Space.l
    when (block) {
        is ModBlock.Ask -> ModAsk(block, acting, modifier)
        is ModBlock.Line -> Surface(
            modifier.fillMaxWidth(), color = if (plain) Color.Transparent else Duet.colors.surface,
            shape = RoundedCornerShape(if (block.first) Radius.l else 0.dp, if (block.first) Radius.l else 0.dp, if (block.last) Radius.l else 0.dp, if (block.last) Radius.l else 0.dp),
        ) {
            Column {
                if (!block.first) Box(Modifier.fillMaxWidth().padding(horizontal = inset).height(1.dp).background(Duet.colors.outline))
                Box(Modifier.padding(horizontal = inset, vertical = Space.xs)) { ModLine(block.laid, acting, around) }
            }
        }
        is ModBlock.One -> when (val row = block.laid.row) {
            is HeadRow -> Column(modifier.padding(top = Space.m)) { SectionTitle(row.head, row.note.ifEmpty { null }) }
            is NumbersRow, is BarsRow -> if (plain) Box(modifier) { ModInside(block.laid, acting, around) } else Card(modifier) { ModInside(block.laid, acting, around) }
            is WordsRow -> ModWords(row, modifier.padding(vertical = Space.xs))
            else -> Box(modifier) { ModInside(block.laid, acting, around) }
        }
    }
}

private val CHIP = RoundedCornerShape(24.dp)
private val LINE_MIN = 32.dp
private val NUMBER_MIN = 88.dp
private const val FITTING = 3
private const val ASK_BORDER = 0.6f
private const val NOW_MILLIS = 30_000L
private const val PULSE_LOW = 0.3f
private const val PULSE_MILLIS = 900
