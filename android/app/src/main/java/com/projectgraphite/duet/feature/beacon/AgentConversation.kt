package com.projectgraphite.duet.feature.beacon

import android.text.format.DateUtils
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyItemScope
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.LazyListState
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.input.clearText
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.ui.design.*
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch

@Composable
internal fun AgentSession(feature: BeaconFeature, sessionId: String, back: (() -> Unit)?) {
    val beacon by feature.view.collectAsState()
    val confirm = LocalConfirm.current
    val acknowledged = stringResource(R.string.beacon_acknowledged)
    val session = beacon.sessions.firstOrNull { it.id == sessionId }
    val list = rememberLazyListState()
    val scope = rememberCoroutineScope()
    DisposableEffect(sessionId) {
        feature.open(sessionId)
        onDispose { feature.close(sessionId) }
    }
    Column(Modifier.fillMaxSize().safeDrawingPadding(), horizontalAlignment = Alignment.CenterHorizontally) {
        TopBar(session?.name?.ifEmpty { null } ?: stringResource(R.string.beacon_session), back, { 1f }, { session?.let { Facts(it) } }) {
            if (session != null && beacon.available && canAcknowledge(session.state)) {
                DuetButton(stringResource(R.string.beacon_acknowledge), ButtonStyle.Quiet, true, compact = true) {
                    feature.acknowledge(sessionId)
                    confirm(acknowledged)
                }
            }
        }
        Box(Modifier.weight(1f).widthIn(max = READING_WIDTH).fillMaxWidth()) {
            Conversation(feature, beacon, session, sessionId, list)
            Latest(list, Modifier.align(Alignment.BottomEnd).padding(Space.l))
        }
        if (session?.takesMessages == true) {
            key(sessionId) {
                Composer(feature, session) { scope.launch { list.animateScrollToItem(0) } }
            }
        }
    }
}

@Composable
private fun Conversation(feature: BeaconFeature, beacon: BeaconView, session: AgentSession?, sessionId: String, list: LazyListState) {
    val outcomes by feature.outcomes.collectAsState()
    val details by feature.details.collectAsState()
    val talks by feature.talks.collectAsState()
    val outgoing by feature.outgoing.collectAsState()
    var showTasks by rememberSaveable(sessionId) { mutableStateOf(false) }
    var allSteps by rememberSaveable(sessionId) { mutableStateOf(false) }
    val talk = talks[sessionId]
    val detail = details[sessionId]
    val rows = remember(talk, outgoing) { talkRows(talk, outgoing.filter { it.session == sessionId }).asReversed() }
    LaunchedEffect(sessionId, talk?.start) {
        if ((talk?.start ?: 0) == 0L) return@LaunchedEffect
        snapshotFlow { list.layoutInfo.visibleItemsInfo.lastOrNull()?.index ?: 0 }.first { it >= list.layoutInfo.totalItemsCount - LOAD_AHEAD }
        feature.earlier(sessionId)
    }
    if (session == null && rows.isEmpty()) {
        EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_session_ended), stringResource(R.string.beacon_session_ended_hint))
        return
    }
    LazyColumn(
        Modifier.fillMaxSize(),
        state = list,
        reverseLayout = true,
        contentPadding = PaddingValues(Space.l),
        verticalArrangement = Arrangement.spacedBy(Space.m, Alignment.Top),
    ) {
        item("now") { Now(session) }
        items(beacon.pending.filter { it.sessionId == sessionId }.asReversed(), key = { "request" + it.id }) { request ->
            RequestCard(feature, request, null, outcomes[request.id], moving())
        }
        if (session != null && detail?.tasks?.isNotEmpty() == true) {
            item("tasks") {
                Expandable(stringResource(R.string.beacon_tasks), showTasks, { showTasks = !showTasks }, badge = {
                    session.taskProgress?.let { (done, total) -> Text(pluralStringResource(R.plurals.beacon_task_progress, total.toInt(), done, total), style = TypeScale.caption, color = Duet.colors.textMuted) }
                }) {
                    detail.tasks.forEach { task ->
                        StepRow(AgentStep("task", task.subject, if (task.done) "done" else "waiting", null), Modifier)
                    }
                }
            }
        }
        items(rows, key = { it.key }, contentType = { it::class }) { row ->
            when (row) {
                is TalkRow.Time -> Time(row.at, moving())
                is TalkRow.Said -> if (row.mine) Mine(row.key, row.text, moving()) else SelectionContainer(moving()) { Text(rememberMarkdown(row.text, links = true), style = TypeScale.body, modifier = Modifier.fillMaxWidth()) }
                is TalkRow.Worked -> Worked(row, moving())
                is TalkRow.Leaving -> Leaving(feature, row.message, moving())
            }
        }
        when {
            talk == null -> item("loading") { Skeleton(listOf(0.9f, 0.7f, 0.8f)) }
            talk.start > 0 -> item("earlier") { Skeleton(listOf(0.8f, 0.6f)) }
            talk.entries.isEmpty() && session != null -> glimpse(session, detail, allSteps) { allSteps = true }
        }
    }
}

private fun LazyListScope.glimpse(session: AgentSession, detail: SessionDetail?, all: Boolean, showAll: () -> Unit) {
    val steps = detail?.steps.orEmpty()
    val hidden = if (all) 0 else (steps.size - RECENT_STEPS).coerceAtLeast(0)
    when {
        detail == null -> item("loading") { Skeleton(listOf(0.9f, 0.7f, 0.8f)) }
        steps.isEmpty() -> item("quiet") { Text(stringResource(R.string.beacon_no_steps), style = TypeScale.small, color = Duet.colors.textMuted) }
        else -> items(steps.withIndex().drop(hidden).asReversed(), key = { "step" + it.index }) { (_, step) -> StepRow(step, moving()) }
    }
    if (hidden > 0) item("more") { DuetButton(stringResource(R.string.beacon_show_earlier, hidden), ButtonStyle.Quiet, true, compact = true, onClick = showAll) }
    item("activity") { SectionTitle(stringResource(R.string.beacon_activity)) }
    (detail?.lastMessage?.ifEmpty { null } ?: session.lastMessage.ifEmpty { null })?.let {
        item("message") {
            Column {
                SectionTitle(stringResource(R.string.beacon_last_message))
                SelectionContainer { Text(rememberMarkdown(it, links = true), style = TypeScale.body) }
            }
        }
    }
}

@Composable
private fun LazyItemScope.moving() = if (Duet.reducedMotion) Modifier else Modifier.animateItem()

@Composable
private fun Latest(list: LazyListState, modifier: Modifier) {
    val scope = rememberCoroutineScope()
    val away by remember(list) { derivedStateOf { list.firstVisibleItemIndex > 1 } }
    Appear(away, modifier) {
        IconAction(DuetIcons.arrowDown, stringResource(R.string.beacon_latest), filled = true) { scope.launch { list.animateScrollToItem(0) } }
    }
}

@Composable
private fun Time(at: Long, modifier: Modifier) {
    val context = LocalContext.current
    Text(
        remember(at) { DateUtils.getRelativeDateTimeString(context, at, DateUtils.DAY_IN_MILLIS, DateUtils.WEEK_IN_MILLIS, 0).toString() },
        style = TypeScale.caption, color = Duet.colors.textFaint, textAlign = TextAlign.Center, modifier = modifier.fillMaxWidth().padding(vertical = Space.xs),
    )
}

@Composable
private fun Mine(key: String, text: String, modifier: Modifier, under: (@Composable () -> Unit)? = null) {
    var whole by rememberSaveable(key) { mutableStateOf(false) }
    var cut by remember(key) { mutableStateOf(false) }
    val you = stringResource(R.string.beacon_you)
    Column(modifier.fillMaxWidth().padding(start = BUBBLE_MARGIN), horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Surface(color = Duet.colors.surfaceRaised, contentColor = Duet.colors.text, shape = BUBBLE) {
            Column(Modifier.animatedSize().padding(horizontal = Space.l, vertical = Space.m)) {
                SelectionContainer {
                    Text(
                        text,
                        style = TypeScale.body,
                        maxLines = if (whole) Int.MAX_VALUE else BUBBLE_LINES,
                        overflow = TextOverflow.Ellipsis,
                        onTextLayout = { cut = it.hasVisualOverflow },
                        modifier = Modifier.semantics { stateDescription = you },
                    )
                }
                if (cut || whole) DuetButton(stringResource(if (whole) R.string.beacon_show_less else R.string.beacon_show_all), ButtonStyle.Quiet, true, compact = true) { whole = !whole }
            }
        }
        under?.invoke()
    }
}

@Composable
private fun Leaving(feature: BeaconFeature, message: Outgoing, modifier: Modifier) {
    Mine("out${message.id}", message.text, modifier) {
        val failed = message.delivery == Delivery.Failed
        StatusText(
            when (message.delivery) {
                Delivery.Waiting -> stringResource(R.string.beacon_waiting)
                Delivery.Sending -> stringResource(R.string.beacon_sending)
                Delivery.Sent -> stringResource(R.string.beacon_done_sent)
                Delivery.Failed -> message.error ?: stringResource(R.string.beacon_failure_lost)
            },
            TypeScale.caption, if (failed) Duet.colors.danger else Duet.colors.textMuted,
        )
        if (failed || message.delivery == Delivery.Waiting) {
            Row {
                DuetButton(stringResource(R.string.beacon_discard), ButtonStyle.Quiet, true, compact = true) { feature.discard(message) }
                if (failed) DuetButton(stringResource(R.string.beacon_try_again), ButtonStyle.Quiet, true, compact = true) { feature.retry(message) }
            }
        }
    }
}

@Composable
private fun Worked(row: TalkRow.Worked, modifier: Modifier) {
    var open by rememberSaveable(row.key) { mutableStateOf(false) }
    val several = row.steps.size > 1
    Column(modifier.fillMaxWidth()) {
        Row(
            Modifier.fillMaxWidth().heightIn(min = if (several) Size.touch else 0.dp).then(if (several) Modifier.tapRow(Modifier.clickable(role = Role.Button) { open = !open }) else Modifier),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(Space.s),
        ) {
            if (several) Text(pluralStringResource(R.plurals.beacon_steps, row.steps.size, row.steps.size), style = TypeScale.label, color = Duet.colors.textMuted)
            Text(if (open) "" else row.steps.last(), style = TypeScale.small, color = Duet.colors.textFaint, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
            if (several) Chevron(if (open) 180f else 0f)
        }
        Reveal(open) {
            Column(Modifier.padding(bottom = Space.s), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
                row.steps.forEach { Text(it, style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 3, overflow = TextOverflow.Ellipsis) }
            }
        }
    }
}

@Composable
private fun Now(session: AgentSession?) {
    val tone = session?.let { stateTone(it.state) }
    when {
        session == null -> Text(stringResource(R.string.beacon_session_ended), style = TypeScale.small, color = Duet.colors.textMuted)
        tone == AgentTone.Working -> Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            val pulse = if (Duet.reducedMotion) null else rememberInfiniteTransition(label = "working").animateFloat(0.3f, 1f, infiniteRepeatable(tween(PULSE_MILLIS), RepeatMode.Reverse), label = "pulse")
            StateDot(tone, Modifier.graphicsLayer { alpha = pulse?.value ?: 1f })
            Spacer(Modifier.width(Space.s))
            StatusText(session.activity, TypeScale.small, Duet.colors.textMuted, maxLines = 2)
        }
        tone == AgentTone.Error && session.error.isNotEmpty() -> Text(session.error, style = TypeScale.small, color = Duet.colors.danger)
        else -> Spacer(Modifier.height(1.dp))
    }
}

@Composable
private fun StepRow(step: AgentStep, modifier: Modifier) {
    val (glyph, colour) = when (step.status) {
        "running" -> "•" to Duet.colors.text
        "failed" -> "✕" to Duet.colors.danger
        "stopped", "waiting" -> "–" to Duet.colors.textFaint
        else -> "✓" to Duet.colors.textMuted
    }
    Row(modifier.fillMaxWidth().heightIn(min = 28.dp).semantics(mergeDescendants = true) { }, verticalAlignment = Alignment.Top) {
        Text(glyph, style = TypeScale.small, color = colour, modifier = Modifier.width(20.dp))
        Text(
            if (step.kind == "task") rememberMarkdown(step.label, blocks = false) else AnnotatedString(step.label.ifEmpty { step.kind }),
            style = TypeScale.small, color = if (step.status == "running") Duet.colors.text else Duet.colors.textMuted,
            maxLines = 3, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f),
        )
        step.durationMs?.let { Text(duration(it).asString(), style = TypeScale.caption, color = Duet.colors.textFaint, modifier = Modifier.padding(start = Space.s)) }
    }
}

@Composable
private fun Facts(session: AgentSession) {
    val tone = stateTone(session.state)
    Row(Modifier.fillMaxWidth().padding(start = Space.l, end = Space.l, bottom = Space.s), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Space.s)) {
        StateDot(tone)
        StatusText(stateWords(session.state).asString(), TypeScale.label, toneColour(tone))
        Text(
            listOf(session.provider(), session.model, session.project, session.branch).filter { it.isNotEmpty() }.joinToString(" · "),
            style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f),
        )
    }
}

@Composable
private fun Composer(feature: BeaconFeature, session: AgentSession, sent: () -> Unit) {
    val link by feature.status.collectAsState()
    val name = session.name.ifEmpty { stringResource(R.string.beacon_session) }
    MessageBox(
        feature, session.id, stringResource(R.string.beacon_reply_to, name), stringResource(R.string.beacon_send_description, name), true,
        when {
            link.state != LinkState.Connected -> stringResource(R.string.beacon_waits_for_pc)
            !session.canPrompt -> stringResource(R.string.beacon_continues_on_pc)
            stateTone(session.state) == AgentTone.Working -> stringResource(R.string.beacon_reads_after_turn)
            else -> null
        }?.let { it to Duet.colors.textMuted },
    ) {
        feature.say(session.id, it.text.toString())
        it.clearText()
        sent()
    }
}

internal val READING_WIDTH = 760.dp
private val BUBBLE = RoundedCornerShape(topStart = Radius.l, topEnd = Radius.l, bottomEnd = Space.xs, bottomStart = Radius.l)
private val BUBBLE_MARGIN = 48.dp
private const val BUBBLE_LINES = 12
private const val RECENT_STEPS = 12
private const val LOAD_AHEAD = 4
private const val PULSE_MILLIS = 900
