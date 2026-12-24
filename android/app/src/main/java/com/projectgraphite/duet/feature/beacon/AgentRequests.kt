package com.projectgraphite.duet.feature.beacon

import androidx.compose.animation.AnimatedVisibility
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
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.wrapContentHeight
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.listSaver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshots.SnapshotStateMap
import androidx.compose.runtime.toMutableStateMap
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.*

@OptIn(ExperimentalLayoutApi::class)
@Composable
internal fun RequestCard(feature: BeaconFeature, request: AgentRequest, session: AgentSession?, outcome: Outcome?, modifier: Modifier, openSession: (() -> Unit)? = null) {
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
        Column(Modifier.padding(start = Space.l, top = Space.m, end = Space.l, bottom = Space.l), verticalArrangement = Arrangement.spacedBy(Space.m)) {
            Row(
                Modifier.fillMaxWidth().heightIn(min = 32.dp).then(if (openSession != null) Modifier.tapRow(Modifier.clickable(role = Role.Button, onClickLabel = stringResource(R.string.beacon_open_session), onClick = openSession)) else Modifier),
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
            if (request.kind != "question" && !plan) Text(title, style = TypeScale.headline, modifier = Modifier.semantics { heading() })
            when (request.kind) {
                "question" -> Question(feature, request, settled, outcome?.done == null, subject)
                "plan" -> {
                    val behind = Duet.colors.background
                    Box(
                        Modifier.fillMaxWidth().clip(Shapes.small).background(behind).heightIn(max = PLAN_HEIGHT).drawWithContent {
                            drawContent()
                            drawRect(Brush.verticalGradient(listOf(behind.copy(alpha = 0f), behind), startY = size.height - PLAN_FADE.toPx()))
                        }.padding(horizontal = Space.m),
                    ) { Markdown(request.plan, Modifier.wrapContentHeight(Alignment.Top, unbounded = true).padding(vertical = Space.m)) }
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
        Markdown(question.question)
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
                ) { Text(rememberInline(option), style = TypeScale.small, fontWeight = FontWeight.Medium, color = if (picked) Duet.colors.background else Duet.colors.text) }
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
                    Markdown(plan, Modifier.padding(bottom = Space.xl), links = true)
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

private const val PREVIEW_LINES = 4
private const val PREVIEW_CHARACTERS = 240
private const val SUBJECT = 100
private val PLAN_HEIGHT = 160.dp
private val PLAN_FADE = 32.dp
