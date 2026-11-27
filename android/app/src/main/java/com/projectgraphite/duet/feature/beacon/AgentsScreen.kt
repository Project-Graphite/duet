package com.projectgraphite.duet.feature.beacon

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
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
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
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
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.PageNavigation
import com.projectgraphite.duet.ui.ButtonStyle
import com.projectgraphite.duet.ui.ConfirmDialog
import com.projectgraphite.duet.ui.Graphite
import com.projectgraphite.duet.ui.GraphiteButton
import com.projectgraphite.duet.ui.LocalConfirm
import com.projectgraphite.duet.ui.ScreenHeader
import com.projectgraphite.duet.ui.Sheet
import com.projectgraphite.duet.ui.tapRow
import kotlinx.coroutines.delay

@Composable
fun AgentsScreen(feature: BeaconFeature, navigation: PageNavigation) {
    val sessionId = navigation.argument
    Box(Modifier.fillMaxSize().background(Graphite.Paper), contentAlignment = Alignment.TopCenter) {
        Column(Modifier.widthIn(max = 640.dp).fillMaxWidth().safeDrawingPadding().imePadding().padding(start = Graphite.Space4, top = Graphite.Space4, end = Graphite.Space4)) {
            if (sessionId == null) AgentList(feature, navigation) else AgentSession(feature, sessionId, navigation.back)
        }
    }
}

@Composable
private fun ColumnScope.AgentList(feature: BeaconFeature, navigation: PageNavigation) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val link by feature.status.collectAsState()
    val now by rememberNow()
    ScreenHeader("Claude agents", navigation.back)
    LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = Graphite.Space8), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
        when {
            link.state != LinkState.Connected -> item("offline") { Message("Not connected", "Connect to your PC to see its agents.") }
            !beacon.available -> item("off") {
                if (beacon.reason == "not-installed") Message("Beacon isn't installed on your PC", "Install Beacon on your PC to see its agents here.")
                else Message("Beacon isn't running on your PC", "Start Beacon on your PC and its agents appear here.")
            }
            beacon.sessions.isEmpty() && beacon.pending.isEmpty() -> item("empty") { Message("No agents running", "Sessions appear here when Claude Code starts on your PC.") }
            else -> {
                if (beacon.pending.isNotEmpty()) item("needs") { Section("Needs you") }
                items(beacon.pending, key = { "request" + it.id }) { request ->
                    RequestCard(feature, request, beacon.sessions.firstOrNull { it.id == request.sessionId }, outcomes[request.id], Modifier.animateItem()) {
                        request.sessionId?.let { navigation.open("$AGENTS/$it") }
                    }
                }
                item("sessions") { Section("Sessions") }
                items(beacon.sessions, key = { "session" + it.id }) { session ->
                    SessionRow(session, now, Modifier.animateItem()) { navigation.open("$AGENTS/${session.id}") }
                }
            }
        }
    }
}

@Composable
private fun ColumnScope.AgentSession(feature: BeaconFeature, sessionId: String, back: () -> Unit) {
    val beacon by feature.view.collectAsState()
    val outcomes by feature.outcomes.collectAsState()
    val details by feature.details.collectAsState()
    val confirm = LocalConfirm.current
    val session = beacon.sessions.firstOrNull { it.id == sessionId }
    val detail = details[sessionId]
    var earlier by rememberSaveable(sessionId) { mutableStateOf(false) }
    DisposableEffect(sessionId) {
        feature.open(sessionId)
        onDispose { feature.open(null) }
    }
    ScreenHeader(session?.name ?: "Session", back) {
        if (session != null && canAcknowledge(session.state)) {
            GraphiteButton("Acknowledge", ButtonStyle.Quiet, true, compact = true) {
                feature.acknowledge(sessionId)
                confirm("Acknowledged")
            }
        }
    }
    LazyColumn(Modifier.weight(1f).fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Graphite.Space3)) {
        if (session == null) {
            item("gone") { Message("This session has ended", "It is no longer on your PC's list.") }
            return@LazyColumn
        }
        item("facts") { Facts(session, Modifier.padding(start = Graphite.Space2)) }
        items(beacon.pending.filter { it.sessionId == sessionId }, key = { "request" + it.id }) { request ->
            RequestCard(feature, request, null, outcomes[request.id], Modifier.animateItem())
        }
        val message = detail?.lastMessage?.ifEmpty { null } ?: session.lastMessage.ifEmpty { null }
        message?.let {
            item("message") {
                Column(verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                    Section("Last message")
                    SelectionContainer { Text(it, style = Graphite.Body) }
                }
            }
        }
        item("activity") { Section("Activity") }
        val steps = detail?.steps.orEmpty()
        when {
            detail == null -> item("loading") { Text("Loading activity…", style = Graphite.Small, color = Graphite.Muted) }
            steps.isEmpty() -> item("quiet") { Text("No steps yet.", style = Graphite.Small, color = Graphite.Muted) }
            else -> stepRows(steps, earlier) { earlier = true }
        }
    }
    if (session != null) Composer(feature, session, feature.promptOutcome(outcomes, sessionId))
}

private fun LazyListScope.stepRows(steps: List<AgentStep>, earlier: Boolean, showEarlier: () -> Unit) {
    val hidden = if (earlier) 0 else (steps.size - RECENT_STEPS).coerceAtLeast(0)
    if (hidden > 0) item("earlier") { GraphiteButton("Show earlier ($hidden)", ButtonStyle.Quiet, true, compact = true, onClick = showEarlier) }
    items(steps.drop(hidden).withIndex().toList(), key = { "step" + (it.index + hidden) }) { (_, step) -> StepRow(step) }
}

@Composable
private fun StepRow(step: AgentStep) {
    val (glyph, colour) = when (step.status) {
        "running" -> "•" to Graphite.Ink
        "failed" -> "✕" to Graphite.Danger
        "stopped" -> "–" to Graphite.Faint
        else -> "✓" to Graphite.Muted
    }
    Row(Modifier.fillMaxWidth().heightIn(min = 28.dp).semantics(mergeDescendants = true) { }, verticalAlignment = Alignment.Top) {
        Text(glyph, style = Graphite.Small, color = colour, modifier = Modifier.width(20.dp))
        Text(step.label.ifEmpty { step.kind }, style = Graphite.Small, color = if (step.status == "running") Graphite.Ink else Graphite.Muted, maxLines = 3, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
        step.durationMs?.let { Text(duration(it), style = Graphite.Micro, color = Graphite.Faint, modifier = Modifier.padding(start = Graphite.Space2)) }
    }
}

@Composable
private fun SessionRow(session: AgentSession, now: Long, modifier: Modifier, open: () -> Unit) {
    val tone = toneColour(stateTone(session.state))
    Row(
        modifier
            .fillMaxWidth()
            .heightIn(min = 64.dp)
            .clip(Graphite.FieldShape)
            .background(if (stateTone(session.state) == AgentTone.Attention) Graphite.Wip.copy(alpha = 0.07f) else Color.Transparent)
            .clickable(role = Role.Button, onClickLabel = "Open", onClick = open)
            .padding(horizontal = Graphite.Space3, vertical = Graphite.Space3),
        verticalAlignment = Alignment.Top,
    ) {
        StateDot(stateTone(session.state), Modifier.padding(top = 7.dp))
        Spacer(Modifier.width(Graphite.Space3))
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(session.name, style = Graphite.Body, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                session.lastEventMs?.let { Text(ago(it, now), style = Graphite.Micro, color = Graphite.Faint, modifier = Modifier.padding(start = Graphite.Space2)) }
            }
            Text(
                buildAnnotatedString {
                    withStyle(SpanStyle(color = tone)) { append(stateWords(session.state)) }
                    listOf(session.project.takeIf { session.title.isNotEmpty() }, session.branch).filterNot { it.isNullOrEmpty() }.forEach { append(" · $it") }
                },
                style = Graphite.Small, color = Graphite.Muted, maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            session.activity.ifEmpty { session.lastMessage }.takeIf { it.isNotEmpty() }?.let {
                Text(it.replace('\n', ' '), style = Graphite.Small, color = Graphite.Faint, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

@Composable
private fun Facts(session: AgentSession, modifier: Modifier) {
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        StateDot(stateTone(session.state))
        Spacer(Modifier.width(Graphite.Space2))
        Text(
            buildAnnotatedString {
                withStyle(SpanStyle(color = toneColour(stateTone(session.state)))) { append(stateWords(session.state)) }
                session.project.takeIf { it.isNotEmpty() }?.let { append(" · $it") }
                session.branch.takeIf { it.isNotEmpty() }?.let { withStyle(SpanStyle(fontFamily = FontFamily.Monospace)) { append(" · $it") } }
            },
            style = Graphite.Small, color = Graphite.Muted,
        )
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun RequestCard(feature: BeaconFeature, request: AgentRequest, session: AgentSession?, outcome: Outcome?, modifier: Modifier, openSession: (() -> Unit)? = null) {
    val haptics = LocalHapticFeedback.current
    val settled = outcome?.busy == true || outcome?.done != null
    val title = when (request.kind) {
        "question" -> "Question"
        "plan" -> "Plan approval"
        else -> request.tool.ifEmpty { "Tool" }
    }
    val subject = (if (request.kind == "tool") gist(request) else "$title: ${gist(request)}").take(SUBJECT)
    var menu by remember { mutableStateOf(false) }
    var stopping by remember { mutableStateOf(false) }
    var reading by remember { mutableStateOf(false) }
    Surface(color = Graphite.Surface, shape = Graphite.CardShape, border = BorderStroke(1.dp, Graphite.Wip.copy(alpha = 0.6f)), modifier = modifier.fillMaxWidth()) {
        Column(Modifier.padding(Graphite.Space4), verticalArrangement = Arrangement.spacedBy(Graphite.Space3)) {
            Row(
                Modifier.fillMaxWidth().heightIn(min = 48.dp).then(if (openSession != null) Modifier.tapRow(Modifier.clickable(role = Role.Button, onClickLabel = "Open session", onClick = openSession)) else Modifier),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                StateDot(AgentTone.Attention)
                Spacer(Modifier.width(Graphite.Space2))
                Text(
                    buildAnnotatedString {
                        withStyle(SpanStyle(color = Graphite.Wip)) { append(ask(request)) }
                        session?.let { append(" · ${it.name}") }
                    },
                    style = Graphite.Small, color = Graphite.Muted, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f),
                )
                request.createdMs?.let { Text(ago(it, rememberNow().value), style = Graphite.Micro, color = Graphite.Faint) }
            }
            Text(title, style = Graphite.H3, modifier = Modifier.semantics { heading() })
            when (request.kind) {
                "question" -> Question(feature, request, settled, outcome?.done == null, subject)
                "plan" -> {
                    Surface(color = Graphite.Paper, shape = Graphite.FieldShape, modifier = Modifier.fillMaxWidth()) {
                        Text(request.plan, style = Graphite.Body, maxLines = PLAN_LINES, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(Graphite.Space3))
                    }
                    GraphiteButton("Read the whole plan", ButtonStyle.Quiet, true, compact = true) { reading = true }
                }
                else -> Preview(request.preview)
            }
            AnimatedVisibility(outcome?.done != null) {
                Text("✓ ${outcome?.done.orEmpty()}", style = Graphite.Small, color = Graphite.Live, fontWeight = FontWeight.Medium)
            }
            outcome?.error?.let { Text(it, style = Graphite.Small, color = Graphite.Danger) }
            if (request.kind != "question" && outcome?.done == null) {
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Graphite.Space2), verticalAlignment = Alignment.CenterVertically) {
                    GraphiteButton(if (request.kind == "plan") "Approve plan" else "Allow", ButtonStyle.Primary, !settled, Modifier.weight(1f), description = "${if (request.kind == "plan") "Approve" else "Allow"} $subject") {
                        haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                        feature.decide(request.id, "allow", if (request.kind == "plan") "Approved" else "Allowed")
                    }
                    GraphiteButton(if (request.kind == "plan") "Reject" else "Deny", ButtonStyle.Secondary, !settled, Modifier.weight(1f), description = "${if (request.kind == "plan") "Reject" else "Deny"} $subject") {
                        haptics.performHapticFeedback(HapticFeedbackType.Reject)
                        feature.decide(request.id, "deny", if (request.kind == "plan") "Rejected" else "Denied")
                    }
                    Box(
                        Modifier.size(48.dp).clip(CircleShape).clickable(enabled = !settled, role = Role.Button, onClickLabel = "More actions") { menu = true }.semantics { contentDescription = "More actions for $subject" },
                        contentAlignment = Alignment.Center,
                    ) { Text("⋯", style = Graphite.H2, color = if (settled) Graphite.Faint else Graphite.Muted) }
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
            ) { Text("Deny and stop Claude", style = Graphite.Body, fontWeight = FontWeight.Medium, color = Graphite.Danger) }
        }
    }
    if (stopping) {
        ConfirmDialog("Deny and stop Claude?", "Claude gets a no and stops its current turn.", "Deny and stop", { stopping = false }) {
            stopping = false
            haptics.performHapticFeedback(HapticFeedbackType.Reject)
            feature.decide(request.id, "denyAndStop", "Denied")
        }
    }
    if (reading) {
        PlanDialog(
            request.plan,
            !settled,
            {
                reading = false
                haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                feature.decide(request.id, "allow", "Approved")
            },
            {
                reading = false
                haptics.performHapticFeedback(HapticFeedbackType.Reject)
                feature.decide(request.id, "deny", "Rejected")
            },
        ) { reading = false }
    }
}

@Composable
private fun Preview(preview: String) {
    var expanded by rememberSaveable(preview) { mutableStateOf(false) }
    val long = preview.lines().size > PREVIEW_LINES || preview.length > PREVIEW_CHARACTERS
    Surface(color = Graphite.Paper, shape = Graphite.FieldShape, modifier = Modifier.fillMaxWidth()) {
        Text(
            preview,
            style = Graphite.Mono.copy(fontSize = 13.sp),
            color = Graphite.Ink,
            maxLines = if (expanded) Int.MAX_VALUE else PREVIEW_LINES,
            overflow = TextOverflow.Ellipsis,
            modifier = Modifier.padding(Graphite.Space3),
        )
    }
    if (long) GraphiteButton(if (expanded) "Show less" else "Show all", ButtonStyle.Quiet, true, compact = true) { expanded = !expanded }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun Question(feature: BeaconFeature, request: AgentRequest, settled: Boolean, open: Boolean, subject: String) {
    val haptics = LocalHapticFeedback.current
    val picks = remember(request.id) { mutableStateMapOf<Int, Set<String>>() }
    val chosen = answers(request.questions, picks)
    request.questions.forEachIndexed { index, question ->
        Text(question.question, style = Graphite.Body)
        if (question.multi) Text("Choose any", style = Graphite.Micro, color = Graphite.Faint)
        FlowRow(horizontalArrangement = Arrangement.spacedBy(Graphite.Space2), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
            question.options.forEach { option ->
                val picked = option in picks[index].orEmpty()
                Box(
                    Modifier
                        .heightIn(min = 48.dp)
                        .clip(CircleShape)
                        .background(if (picked) Graphite.Ink else Color.Transparent)
                        .border(1.dp, if (picked) Graphite.Ink else Graphite.Line, CircleShape)
                        .toggleable(picked, enabled = !settled, role = if (question.multi) Role.Checkbox else Role.RadioButton) { on ->
                            picks[index] = when {
                                !question.multi -> setOf(option)
                                on -> picks[index].orEmpty() + option
                                else -> picks[index].orEmpty() - option
                            }
                        }
                        .semantics { stateDescription = if (picked) "Chosen" else "Not chosen" }
                        .padding(horizontal = Graphite.Space4, vertical = Graphite.Space3),
                    contentAlignment = Alignment.Center,
                ) { Text(option, style = Graphite.Small, fontWeight = FontWeight.Medium, color = if (picked) Graphite.Paper else Graphite.Ink) }
            }
        }
    }
    if (open) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
        GraphiteButton("Send answer", ButtonStyle.Primary, !settled && chosen != null, Modifier.weight(1f), description = "Send answer to $subject") {
            haptics.performHapticFeedback(HapticFeedbackType.Confirm)
            chosen?.let { feature.answer(request.id, it) }
        }
        GraphiteButton("Dismiss", ButtonStyle.Secondary, !settled, Modifier.weight(1f), description = "Dismiss $subject") {
            haptics.performHapticFeedback(HapticFeedbackType.Reject)
            feature.decide(request.id, "deny", "Dismissed")
        }
    }
}

@Composable
private fun PlanDialog(plan: String, open: Boolean, approve: () -> Unit, reject: () -> Unit, close: () -> Unit) {
    Dialog(close, DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(color = Graphite.Paper, modifier = Modifier.fillMaxSize()) {
            Column(Modifier.safeDrawingPadding().padding(horizontal = Graphite.Space4)) {
                ScreenHeader("Plan", close)
                SelectionContainer(Modifier.weight(1f).verticalScroll(rememberScrollState())) {
                    Text(plan, style = Graphite.Body, modifier = Modifier.padding(bottom = Graphite.Space6))
                }
                if (open) {
                    Row(Modifier.fillMaxWidth().padding(vertical = Graphite.Space3), horizontalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                        GraphiteButton("Approve plan", ButtonStyle.Primary, true, Modifier.weight(1f), onClick = approve)
                        GraphiteButton("Reject", ButtonStyle.Secondary, true, Modifier.weight(1f), onClick = reject)
                    }
                }
            }
        }
    }
}

@Composable
private fun Composer(feature: BeaconFeature, session: AgentSession, outcome: Outcome?) {
    val haptics = LocalHapticFeedback.current
    val text = rememberTextFieldState(feature.draft(session.id))
    LaunchedEffect(text) { snapshotFlow { text.text.toString() }.collect { feature.keep(session.id, it) } }
    LaunchedEffect(outcome?.done) { if (outcome?.done != null) text.clearText() }
    val length = text.text.length
    HorizontalDivider(color = Graphite.LineSoft, thickness = 1.dp)
    Column(Modifier.fillMaxWidth().padding(vertical = Graphite.Space3), verticalArrangement = Arrangement.spacedBy(Graphite.Space1)) {
        Row(verticalAlignment = Alignment.Bottom) {
            Surface(color = Graphite.Surface, shape = Graphite.FieldShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.weight(1f)) {
                BasicTextField(
                    state = text,
                    inputTransformation = InputTransformation.maxLengthTrim(MAX_PROMPT),
                    lineLimits = TextFieldLineLimits.MultiLine(1, 6),
                    textStyle = Graphite.Body.copy(color = Graphite.Ink),
                    cursorBrush = SolidColor(Graphite.Ink),
                    decorator = { field ->
                        Box {
                            if (length == 0) Text("Reply to ${session.name}", style = Graphite.Body, color = Graphite.Faint, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            field()
                        }
                    },
                    modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(horizontal = Graphite.Space3, vertical = Graphite.Space3).semantics { contentDescription = "Reply to ${session.name}" },
                )
            }
            Spacer(Modifier.width(Graphite.Space2))
            GraphiteButton("Send", ButtonStyle.Primary, text.text.isNotBlank() && outcome?.busy != true, description = "Send reply to ${session.name}") {
                haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                feature.prompt(session.id, text.text.toString())
            }
        }
        val status = when {
            outcome?.busy == true -> "Sending…" to Graphite.Muted
            outcome?.error != null -> outcome.error to Graphite.Danger
            outcome?.done != null -> outcome.done to Graphite.Live
            length > MAX_PROMPT - COUNTER_FROM -> "%,d / %,d".format(length, MAX_PROMPT) to if (length >= MAX_PROMPT) Graphite.Danger else Graphite.Muted
            else -> null
        }
        status?.let { (words, colour) -> Text(words, style = Graphite.Micro, color = colour, modifier = Modifier.padding(start = Graphite.Space1)) }
    }
}

@Composable
private fun Section(title: String) {
    Text(title, style = Graphite.H3, color = Graphite.Muted, modifier = Modifier.padding(top = Graphite.Space3, bottom = Graphite.Space1).semantics { heading() })
}

@Composable
private fun Message(title: String, detail: String) {
    Column(Modifier.fillMaxWidth().padding(vertical = Graphite.Space8), verticalArrangement = Arrangement.spacedBy(Graphite.Space2), horizontalAlignment = Alignment.CenterHorizontally) {
        Text(title, style = Graphite.H3)
        Text(detail, style = Graphite.Small, color = Graphite.Muted)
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
    AgentTone.Attention -> Graphite.Wip
    AgentTone.Working -> Graphite.Ink
    AgentTone.Done -> Graphite.Live
    AgentTone.Error -> Graphite.Danger
    AgentTone.Calm -> Graphite.Muted
}

@Composable
private fun rememberNow() = produceState(System.currentTimeMillis()) {
    while (true) {
        delay(NOW_MILLIS)
        value = System.currentTimeMillis()
    }
}

private const val AGENTS = "agents"
private const val PREVIEW_LINES = 4
private const val PREVIEW_CHARACTERS = 240
private const val RECENT_STEPS = 12
private const val COUNTER_FROM = 1_000
private const val NOW_MILLIS = 30_000L
private const val SUBJECT = 100
private const val PLAN_LINES = 6
