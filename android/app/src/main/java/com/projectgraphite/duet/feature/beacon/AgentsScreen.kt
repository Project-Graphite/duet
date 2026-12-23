package com.projectgraphite.duet.feature.beacon

import com.projectgraphite.duet.ui.design.*
import com.projectgraphite.duet.R
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.InputTransformation
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.text.input.clearText
import androidx.compose.foundation.text.input.maxLengthTrim
import androidx.compose.foundation.text.input.rememberTextFieldState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.VerticalDivider
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.listSaver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.runtime.snapshots.SnapshotStateMap
import androidx.compose.runtime.toMutableStateMap
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import kotlinx.coroutines.delay

@Composable
fun AgentsScreen(feature: BeaconFeature, navigation: PageNavigation) {
    var picked by rememberSaveable { mutableStateOf<String?>(null) }
    BoxWithConstraints(Modifier.fillMaxSize().background(Duet.colors.background)) {
        if (maxWidth < SPLIT_FROM) {
            val sessionId = navigation.argument
            if (sessionId == null) AgentList(feature, navigation.back, null) { navigation.open("$AGENTS/$it") } else AgentSession(feature, sessionId, navigation.back)
            return@BoxWithConstraints
        }
        val selected = picked ?: navigation.argument
        Row(Modifier.fillMaxSize()) {
            Box(Modifier.width(LIST_WIDTH).fillMaxHeight().consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.End))) {
                AgentList(feature, navigation.back, selected) { picked = it }
            }
            VerticalDivider(color = Duet.colors.outline)
            Box(Modifier.weight(1f).fillMaxHeight().consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.Start))) {
                if (selected == null) {
                    Box(Modifier.fillMaxSize().safeDrawingPadding(), contentAlignment = Alignment.Center) {
                        EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_pick_session), stringResource(R.string.beacon_pick_session_hint))
                    }
                } else {
                    AgentSession(feature, selected, null)
                }
            }
        }
    }
}

@Composable
private fun AgentList(feature: BeaconFeature, back: (() -> Unit)?, selected: String?, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val link by feature.status.collectAsState()
    val now by rememberNow()
    val motion = !Duet.reducedMotion
    val sessions = remember(beacon) { beacon.sessions.associateBy { it.id } }
    val sections = remember(beacon) { beacon.sessionSections() }
    ListScaffold(stringResource(R.string.beacon_agents), back) {
        when {
            link.state != LinkState.Connected -> item("offline") { EmptyState(DuetIcons.link, link.label.asString(), stringResource(R.string.beacon_offline_hint)) }
            !beacon.available -> item("off") {
                if (beacon.reason == "not-installed") EmptyState(DuetIcons.download, stringResource(R.string.beacon_not_installed), stringResource(R.string.beacon_not_installed_hint))
                else EmptyState(DuetIcons.power, stringResource(R.string.beacon_not_running), stringResource(R.string.beacon_not_running_hint))
            }
            beacon.visibleSessions.isEmpty() && beacon.pending.isEmpty() -> item("empty") { EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_no_sessions), stringResource(R.string.beacon_no_sessions_hint)) }
            else -> {
                if (beacon.pending.isNotEmpty()) item("needs") { SectionTitle(stringResource(R.string.beacon_needs_you)) }
                items(beacon.pending, key = { "request" + it.id }) { request ->
                    RequestCard(feature, request, sessions[request.sessionId], outcomes[request.id], if (motion) Modifier.animateItem() else Modifier,
                        sessions[request.sessionId]?.let { session -> { open(session.id) } })
                }
                SessionSection.entries.forEach { section ->
                    sections[section]?.let { group ->
                        item(section.name) { SectionTitle(stringResource(section.title)) }
                        items(group, key = { "session" + it.id }) { session ->
                            SessionRow(session, now, session.id == selected, if (motion) Modifier.animateItem() else Modifier) { open(session.id) }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun AgentSession(feature: BeaconFeature, sessionId: String, back: (() -> Unit)?) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val details by feature.details.collectAsState()
    val confirm = LocalConfirm.current
    val acknowledged = stringResource(R.string.beacon_acknowledged)
    val session = beacon.sessions.firstOrNull { it.id == sessionId }
    val detail = details[sessionId]
    var earlier by rememberSaveable(sessionId) { mutableStateOf(false) }
    var showTasks by rememberSaveable(sessionId) { mutableStateOf(false) }
    DisposableEffect(sessionId) {
        feature.open(sessionId)
        onDispose { feature.open(null) }
    }
    Column(Modifier.fillMaxSize().safeDrawingPadding().imePadding()) {
        TopBar(session?.name?.ifEmpty { null } ?: stringResource(R.string.beacon_session), back, { 1f }) {
            if (session != null && canAcknowledge(session.state)) {
                DuetButton(stringResource(R.string.beacon_acknowledge), ButtonStyle.Quiet, true, compact = true) {
                    feature.acknowledge(sessionId)
                    confirm(acknowledged)
                }
            }
        }
        LazyColumn(Modifier.weight(1f).fillMaxWidth(), contentPadding = PaddingValues(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            if (session == null) {
                item("gone") { EmptyState(DuetIcons.sparkle, stringResource(R.string.beacon_session_ended), stringResource(R.string.beacon_session_ended_hint)) }
                return@LazyColumn
            }
            item("facts") { Facts(session, Modifier) }
            items(beacon.pending.filter { it.sessionId == sessionId }, key = { "request" + it.id }) { request ->
                RequestCard(feature, request, null, outcomes[request.id], if (Duet.reducedMotion) Modifier else Modifier.animateItem())
            }
            if (detail?.tasks?.isNotEmpty() == true) {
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
            val message = detail?.lastMessage?.ifEmpty { null } ?: session.lastMessage.ifEmpty { null }
            message?.let {
                item("message") {
                    Column {
                        SectionTitle(stringResource(R.string.beacon_last_message))
                        SelectionContainer { Text(rememberMarkdown(it, links = true), style = TypeScale.body) }
                    }
                }
            }
            item("activity") { SectionTitle(stringResource(R.string.beacon_activity)) }
            val steps = detail?.steps.orEmpty()
            when {
                detail == null -> item("loading") { Skeleton(listOf(0.9f, 0.7f, 0.8f)) }
                steps.isEmpty() -> item("quiet") { Text(stringResource(R.string.beacon_no_steps), style = TypeScale.small, color = Duet.colors.textMuted) }
                else -> stepRows(steps, earlier) { earlier = true }
            }
        }
        if (session?.canPrompt == true) key(sessionId) { Composer(feature, session, feature.promptOutcome(outcomes, sessionId)) }
    }
}
private fun LazyListScope.stepRows(steps: List<AgentStep>, earlier: Boolean, showEarlier: () -> Unit) {
    val hidden = if (earlier) 0 else (steps.size - RECENT_STEPS).coerceAtLeast(0)
    if (hidden > 0) item("earlier") { DuetButton(stringResource(R.string.beacon_show_earlier, hidden), ButtonStyle.Quiet, true, compact = true, onClick = showEarlier) }
    items(steps.drop(hidden).withIndex().toList(), key = { "step" + (it.index + hidden) }) { (_, step) -> StepRow(step, if (Duet.reducedMotion) Modifier else Modifier.animateItem()) }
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
private fun SessionRow(session: AgentSession, now: Long, selected: Boolean, modifier: Modifier, open: () -> Unit) {
    val tone = toneColour(stateTone(session.state))
    val words = stateWords(session.state).asString()
    val provider = session.provider()
    val progress = session.taskProgress
    Row(
        modifier
            .fillMaxWidth()
            .heightIn(min = 64.dp)
            .clip(Shapes.large)
            .background(if (selected) Duet.colors.surfaceRaised else Duet.colors.surface)
            .border(1.dp, if (selected) Duet.colors.outlineStrong else Duet.colors.surface, Shapes.large)
            .clickable(role = Role.Button, onClickLabel = stringResource(R.string.beacon_open), onClick = open)
            .padding(Space.l),
        verticalAlignment = Alignment.Top,
    ) {
        StateDot(stateTone(session.state), Modifier.padding(top = 7.dp))
        Spacer(Modifier.width(Space.m))
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(session.name.ifEmpty { stringResource(R.string.beacon_session) }, style = TypeScale.body, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                session.lastEventMs?.let { Text(ago(it, now).asString(), style = TypeScale.caption, color = Duet.colors.textFaint, modifier = Modifier.padding(start = Space.s)) }
            }
            Text(
                buildAnnotatedString {
                    withStyle(SpanStyle(color = tone)) { append(words) }
                    append(" · $provider")
                    session.project.takeIf { session.title.isNotEmpty() && it.isNotEmpty() }?.let { append(" · $it") }
                },
                style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            progress?.let { (done, total) -> Text(pluralStringResource(R.plurals.beacon_task_progress, total.toInt(), done, total), style = TypeScale.caption, color = Duet.colors.textMuted) }
            if (session.activity.isNotEmpty() || session.lastMessage.isNotEmpty()) {
                val summary = session.activity.ifEmpty { rememberMarkdown(session.lastMessage).text }
                Text(summary.replace('\n', ' '), style = TypeScale.small, color = Duet.colors.textFaint, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

@Composable
private fun Facts(session: AgentSession, modifier: Modifier) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            StateDot(stateTone(session.state))
            Spacer(Modifier.width(Space.s))
            Text(stateWords(session.state).asString(), style = TypeScale.small, color = toneColour(stateTone(session.state)))
        }
        Text(listOf(session.provider(), session.model, session.project, session.branch).filter { it.isNotEmpty() }.joinToString(" · "),
            style = TypeScale.small, color = Duet.colors.textMuted)
    }
}

@Composable
private fun AgentSession.provider() = providerName ?: stringResource(R.string.beacon_external_agent)

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RequestCard(feature: BeaconFeature, request: AgentRequest, session: AgentSession?, outcome: Outcome?, modifier: Modifier, openSession: (() -> Unit)? = null) {
    val haptics = LocalHapticFeedback.current
    val settled = outcome?.settled == true
    val title = when (request.kind) {
        "question" -> stringResource(R.string.beacon_question)
        "plan" -> stringResource(R.string.beacon_plan_approval)
        else -> request.tool.ifEmpty { stringResource(R.string.beacon_tool) }
    }
    val subject = (if (request.kind == "tool") gist(request).asString() else stringResource(R.string.beacon_request_subject, title, gist(request).asString())).take(SUBJECT)
    val askText = ask(request).asString()
    val sessionLine = session?.let { stringResource(R.string.beacon_request_session, it.name.ifEmpty { stringResource(R.string.beacon_session) }, it.provider()) }
    val plan = request.kind == "plan"
    val denyAndStop = stringResource(R.string.beacon_deny_and_stop)
    val denied = stringResource(R.string.beacon_done_denied)
    val approved = stringResource(R.string.beacon_done_approved)
    val rejected = stringResource(R.string.beacon_done_rejected)
    var menu by rememberSaveable(request.id) { mutableStateOf(false) }
    var stopping by rememberSaveable(request.id) { mutableStateOf(false) }
    var reading by rememberSaveable(request.id) { mutableStateOf(false) }
    Surface(color = Duet.colors.surface, shape = Shapes.large, border = BorderStroke(1.dp, Duet.colors.warning.copy(alpha = 0.6f)), modifier = modifier.fillMaxWidth()) {
        Column(Modifier.padding(Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            Row(
                Modifier.fillMaxWidth().heightIn(min = 48.dp).then(if (openSession != null) Modifier.tapRow(Modifier.clickable(role = Role.Button, onClickLabel = stringResource(R.string.beacon_open_session), onClick = openSession)) else Modifier),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                StateDot(AgentTone.Attention)
                Spacer(Modifier.width(Space.s))
                Text(
                    buildAnnotatedString {
                        withStyle(SpanStyle(color = Duet.colors.warning)) { append(askText) }
                        sessionLine?.let { append(" · $it") }
                    },
                    style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f),
                )
                request.createdMs?.let { Text(ago(it, rememberNow().value).asString(), style = TypeScale.caption, color = Duet.colors.textFaint) }
            }
            Text(title, style = TypeScale.headline, modifier = Modifier.semantics { heading() })
            when (request.kind) {
                "question" -> Question(feature, request, settled, outcome?.done == null, subject)
                "plan" -> {
                    Surface(color = Duet.colors.background, shape = Shapes.small, modifier = Modifier.fillMaxWidth()) {
                        Text(rememberMarkdown(request.plan), style = TypeScale.body, maxLines = PLAN_LINES, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(Space.m))
                    }
                    DuetButton(stringResource(R.string.beacon_read_plan), ButtonStyle.Quiet, true, compact = true) { reading = true }
                }
                else -> Preview(request.preview)
            }
            AnimatedVisibility(outcome?.done != null) {
                Text("✓ ${outcome?.done.orEmpty()}", style = TypeScale.small, color = Duet.colors.positive, fontWeight = FontWeight.Medium)
            }
            outcome?.error?.let { Text(it, style = TypeScale.small, color = Duet.colors.danger) }
            if (request.kind != "question" && outcome?.done == null) {
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Space.s), verticalAlignment = Alignment.CenterVertically) {
                    val allowDone = stringResource(if (plan) R.string.beacon_done_approved else R.string.beacon_done_allowed)
                    val denyDone = stringResource(if (plan) R.string.beacon_done_rejected else R.string.beacon_done_denied)
                    DuetButton(stringResource(if (plan) R.string.beacon_approve_plan else R.string.beacon_action_allow), ButtonStyle.Primary, !settled, Modifier.weight(1f), description = stringResource(if (plan) R.string.beacon_approve_description else R.string.beacon_allow_description, subject)) {
                        haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                        feature.decide(request.id, "allow", allowDone)
                    }
                    DuetButton(stringResource(if (plan) R.string.beacon_reject else R.string.beacon_action_deny), ButtonStyle.Secondary, !settled, Modifier.weight(1f), description = stringResource(if (plan) R.string.beacon_reject_description else R.string.beacon_deny_description, subject)) {
                        haptics.performHapticFeedback(HapticFeedbackType.Reject)
                        feature.decide(request.id, "deny", denyDone)
                    }
                    IconAction(DuetIcons.more, stringResource(R.string.beacon_more_actions, subject), enabled = !settled, tint = Duet.colors.textMuted) { menu = true }
                }
            }
        }
    }
    if (menu) {
        Sheet(title, { menu = false }) { close ->
            Row(
                Modifier.fillMaxWidth().heightIn(min = 48.dp).tapRow(Modifier.clickable(role = Role.Button) {
                    close()
                    stopping = true
                }),
                verticalAlignment = Alignment.CenterVertically,
            ) { Text(denyAndStop, style = TypeScale.body, fontWeight = FontWeight.Medium, color = Duet.colors.danger) }
        }
    }
    if (stopping) {
        ConfirmDialog(stringResource(R.string.beacon_deny_and_stop_title), stringResource(R.string.beacon_deny_and_stop_body), stringResource(R.string.beacon_deny_and_stop_confirm), { stopping = false }) {
            stopping = false
            haptics.performHapticFeedback(HapticFeedbackType.Reject)
            feature.decide(request.id, "denyAndStop", denied)
        }
    }
    if (reading) {
        PlanDialog(
            request.plan,
            !settled,
            {
                reading = false
                haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                feature.decide(request.id, "allow", approved)
            },
            {
                reading = false
                haptics.performHapticFeedback(HapticFeedbackType.Reject)
                feature.decide(request.id, "deny", rejected)
            },
        ) { reading = false }
    }
}

@Composable
private fun Preview(preview: String) {
    var expanded by rememberSaveable(preview) { mutableStateOf(false) }
    val long = preview.lines().size > PREVIEW_LINES || preview.length > PREVIEW_CHARACTERS
    Surface(color = Duet.colors.background, shape = Shapes.small, modifier = Modifier.fillMaxWidth()) {
        Text(
            preview,
            style = TypeScale.mono.copy(fontSize = 13.sp),
            color = Duet.colors.text,
            maxLines = if (expanded) Int.MAX_VALUE else PREVIEW_LINES,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.padding(Space.m),
        )
    }
    if (long) DuetButton(stringResource(if (expanded) R.string.beacon_show_less else R.string.beacon_show_all), ButtonStyle.Quiet, true, compact = true) { expanded = !expanded }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Question(feature: BeaconFeature, request: AgentRequest, settled: Boolean, open: Boolean, subject: String) {
    val haptics = LocalHapticFeedback.current
    val picks = rememberSaveable(
        request.id,
        saver = listSaver<SnapshotStateMap<Int, Set<String>>, List<String>>(
            { picked -> picked.map { (question, options) -> listOf(question.toString()) + options } },
            { saved -> saved.map { it.first().toInt() to it.drop(1).toSet() }.toMutableStateMap() },
        ),
    ) { mutableStateMapOf() }
    val chosen = answers(request.questions, picks)
    val chosenText = stringResource(R.string.beacon_chosen)
    val notChosenText = stringResource(R.string.beacon_not_chosen)
    val dismissed = stringResource(R.string.beacon_done_dismissed)
    request.questions.forEachIndexed { index, question ->
        Text(rememberMarkdown(question.question), style = TypeScale.body)
        if (question.multi) Text(stringResource(R.string.beacon_choose_any), style = TypeScale.caption, color = Duet.colors.textFaint)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Space.s), verticalArrangement = Arrangement.spacedBy(Space.s)) {
            question.options.forEach { option ->
                val picked = option in picks[index].orEmpty()
                Box(
                    Modifier
                        .heightIn(min = 48.dp)
                        .clip(CircleShape)
                        .background(if (picked) Duet.colors.text else Color.Transparent)
                        .border(1.dp, if (picked) Duet.colors.text else Duet.colors.outline, CircleShape)
                        .toggleable(picked, enabled = !settled, role = if (question.multi) Role.Checkbox else Role.RadioButton) { on ->
                            picks[index] = when {
                                !question.multi -> setOf(option)
                                on -> picks[index].orEmpty() + option
                                else -> picks[index].orEmpty() - option
                            }
                        }
                        .semantics { stateDescription = if (picked) chosenText else notChosenText }
                        .padding(horizontal = Space.l, vertical = Space.m),
                    contentAlignment = Alignment.Center,
                ) { Text(rememberMarkdown(option, blocks = false), style = TypeScale.small, fontWeight = FontWeight.Medium, color = if (picked) Duet.colors.background else Duet.colors.text) }
            }
        }
    }
    if (open) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
        DuetButton(stringResource(R.string.beacon_send_answer), ButtonStyle.Primary, !settled && chosen != null, Modifier.weight(1f), description = stringResource(R.string.beacon_send_answer_description, subject)) {
            haptics.performHapticFeedback(HapticFeedbackType.Confirm)
            chosen?.let { feature.answer(request.id, it) }
        }
        DuetButton(stringResource(R.string.beacon_dismiss), ButtonStyle.Secondary, !settled, Modifier.weight(1f), description = stringResource(R.string.beacon_dismiss_description, subject)) {
            haptics.performHapticFeedback(HapticFeedbackType.Reject)
            feature.decide(request.id, "deny", dismissed)
        }
    }
}

@Composable
private fun PlanDialog(plan: String, open: Boolean, approve: () -> Unit, reject: () -> Unit, close: () -> Unit) {
    Dialog(close, DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(color = Duet.colors.background, modifier = Modifier.fillMaxSize()) {
            Column(Modifier.safeDrawingPadding()) {
                TopBar(stringResource(R.string.beacon_plan), close, { 1f })
                SelectionContainer(Modifier.weight(1f).verticalScroll(rememberScrollState()).padding(horizontal = Space.l, vertical = Space.m)) {
                    Text(rememberMarkdown(plan, links = true), style = TypeScale.body, modifier = Modifier.padding(bottom = Space.xl))
                }
                if (open) {
                    Row(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = Space.m), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                        DuetButton(stringResource(R.string.beacon_approve_plan), ButtonStyle.Primary, true, Modifier.weight(1f), onClick = approve)
                        DuetButton(stringResource(R.string.beacon_reject), ButtonStyle.Secondary, true, Modifier.weight(1f), onClick = reject)
                    }
                }
            }
        }
    }
}

@Composable
private fun rememberMarkdown(text: String, links: Boolean = false, blocks: Boolean = true) =
    remember(text, links, blocks) { markdown(text, links, blocks) }

@Composable
private fun Composer(feature: BeaconFeature, session: AgentSession, outcome: Outcome?) {
    val haptics = LocalHapticFeedback.current
    val text = rememberTextFieldState(feature.draft(session.id))
    LaunchedEffect(text) { snapshotFlow { text.text.toString() }.collect { feature.keep(session.id, it) } }
    LaunchedEffect(outcome?.done) { if (outcome?.done != null) text.clearText() }
    val length = text.text.length
    val replyTo = stringResource(R.string.beacon_reply_to, session.name.ifEmpty { stringResource(R.string.beacon_session) })
    val sending = stringResource(R.string.beacon_sending)
    HorizontalDivider(color = Duet.colors.surfaceRaised, thickness = 1.dp)
    Column(Modifier.fillMaxWidth().padding(horizontal = Space.l, vertical = Space.m), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Row(verticalAlignment = Alignment.Bottom) {
            Surface(color = Duet.colors.surface, shape = Shapes.small, border = BorderStroke(1.dp, Duet.colors.outline), modifier = Modifier.weight(1f)) {
                BasicTextField(
                    state = text,
                    inputTransformation = InputTransformation.maxLengthTrim(MAX_PROMPT),
                    lineLimits = TextFieldLineLimits.MultiLine(1, 6),
                    textStyle = TypeScale.body.copy(color = Duet.colors.text),
                    cursorBrush = SolidColor(Duet.colors.text),
                    decorator = { field ->
                        Box {
                            if (length == 0) Text(replyTo, style = TypeScale.body, color = Duet.colors.textFaint, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            field()
                        }
                    },
                    modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(horizontal = Space.m, vertical = Space.m).semantics { contentDescription = replyTo },
                )
            }
            Spacer(Modifier.width(Space.s))
            DuetButton(stringResource(R.string.beacon_send), ButtonStyle.Primary, text.text.isNotBlank() && outcome?.busy != true, description = stringResource(R.string.beacon_send_description, session.name.ifEmpty { stringResource(R.string.beacon_session) })) {
                haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                feature.prompt(session.id, text.text.toString())
            }
        }
        val status = when {
            outcome?.busy == true -> sending to Duet.colors.textMuted
            outcome?.error != null -> outcome.error to Duet.colors.danger
            outcome?.done != null -> outcome.done to Duet.colors.positive
            length > MAX_PROMPT - COUNTER_FROM -> "%,d / %,d".format(length, MAX_PROMPT) to if (length >= MAX_PROMPT) Duet.colors.danger else Duet.colors.textMuted
            else -> null
        }
        status?.let { (words, colour) -> Text(words, style = TypeScale.caption, color = colour, modifier = Modifier.padding(start = Space.xs)) }
    }
}

@Composable
private fun StateDot(tone: AgentTone, modifier: Modifier = Modifier) {
    val colour = toneColour(tone)
    Box(modifier.size(14.dp), contentAlignment = Alignment.Center) {
        if (tone == AgentTone.Attention) Box(Modifier.size(14.dp).border(1.5.dp, colour.copy(alpha = 0.45f), CircleShape))
        Box(Modifier.size(8.dp).background(colour, CircleShape))
    }
}

@Composable
private fun toneColour(tone: AgentTone) = when (tone) {
    AgentTone.Attention -> Duet.colors.warning
    AgentTone.Working -> Duet.colors.text
    AgentTone.Done -> Duet.colors.positive
    AgentTone.Error -> Duet.colors.danger
    AgentTone.Calm -> Duet.colors.textMuted
}

@Composable
private fun rememberNow() = produceState(System.currentTimeMillis()) {
    while (true) {
        delay(NOW_MILLIS)
        value = System.currentTimeMillis()
    }
}

private const val AGENTS = "agents"
private val SPLIT_FROM = 720.dp
private val LIST_WIDTH = 360.dp
private const val PREVIEW_LINES = 4
private const val PREVIEW_CHARACTERS = 240
private const val RECENT_STEPS = 12
private const val COUNTER_FROM = 1_000
private const val NOW_MILLIS = 30_000L
private const val SUBJECT = 100
private const val PLAN_LINES = 6

@Composable
fun AgentsWidget(feature: BeaconFeature, open: (String) -> Unit) {
    val beacon by feature.view.collectAsState()
    val first = beacon.pending.firstOrNull()
    WidgetFrame(stringResource(R.string.beacon_agents), DuetIcons.sparkle, onOpen = { open(first?.sessionId?.takeIf { id -> beacon.sessions.any { it.id == id } }?.let { "$AGENTS/$it" } ?: AGENTS) }) {
        Text(
            when {
                !beacon.available -> stringResource(R.string.beacon_widget_not_running)
                beacon.pending.isNotEmpty() -> pluralStringResource(R.plurals.beacon_need_you, beacon.pending.size, beacon.pending.size)
                else -> pluralStringResource(R.plurals.beacon_sessions, beacon.visibleSessions.size, beacon.visibleSessions.size)
            },
            style = TypeScale.headline,
            color = if (beacon.pending.isNotEmpty()) Duet.colors.warning else Duet.colors.text,
        )
        first?.let { Text(stringResource(R.string.beacon_widget_request, ask(it).asString(), gist(it).asString()), style = TypeScale.small, color = Duet.colors.textMuted, maxLines = 2, overflow = TextOverflow.Ellipsis) }
    }
}
