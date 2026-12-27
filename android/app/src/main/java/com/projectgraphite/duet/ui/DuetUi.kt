package com.projectgraphite.duet.ui

import android.content.Context
import androidx.activity.compose.PredictiveBackHandler
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.listSaver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.runtime.setValue
import androidx.compose.runtime.toMutableStateList
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.content.edit
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ABOUT
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.SHARING
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.feature.files.FilesFeature
import com.projectgraphite.duet.feature.mods.MOD_PAGE
import com.projectgraphite.duet.feature.updates.CHANGELOG
import com.projectgraphite.duet.feature.updates.ChangelogScreen
import com.projectgraphite.duet.ui.design.Appear
import com.projectgraphite.duet.ui.design.AxisTransition
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.CONFIRM_MILLIS
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcon
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.LocalConfirm
import com.projectgraphite.duet.ui.design.Motion
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Size
import com.projectgraphite.duet.ui.design.motion
import com.projectgraphite.duet.ui.design.pressFeedback
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first

class Tab(val route: String, val title: String, val icon: ImageVector, val badge: Int = 0)

@Composable
fun DuetUi(link: Link, resumeCount: Int, requested: String?, handled: () -> Unit) {
    val routes = rememberSaveable(saver = listSaver({ it.toList() }, { it.toMutableStateList() })) { mutableStateListOf(HOME) }
    val tabState = rememberSaveableStateHolder()
    var message by remember { mutableStateOf<String?>(null) }
    val pairing by link.pairing.pendingPairing.collectAsState()
    val homes by link.homes.collectAsState(emptyList())
    val homeTitle = stringResource(R.string.ui_home)
    val settingsTitle = stringResource(R.string.settings_title)
    val tabs = remember(homes, homeTitle, settingsTitle) {
        listOf(Tab(HOME, homeTitle, DuetIcons.home)) + homes.flatMap(FeatureHome::pages).filter(Page::listed).map { Tab(it.id, it.title, it.icon, it.badge) } + Tab(SETTINGS, settingsTitle, DuetIcons.settings)
    }
    val select: (String) -> Unit = { tab ->
        routes.clear()
        routes.add(tab)
    }
    val back: () -> Unit = { if (routes.size > 1) routes.removeAt(routes.lastIndex) else select(HOME) }
    val open: (String) -> Unit = { if (tabs.any { tab -> tab.route == it }) select(it) else routes.add(it) }
    LaunchedEffect(requested) {
        requested?.let {
            val parent = it.substringBefore('/')
            routes.clear()
            if (parent != it || tabs.none { tab -> tab.route == it }) routes.add(if (tabs.any { tab -> tab.route == parent }) parent else if (it in SETTINGS_PAGES) SETTINGS else HOME)
            if (routes.lastOrNull() != it) routes.add(it)
            handled()
        }
    }
    val chosen by link.selection.collectAsState()
    var applied by remember { mutableStateOf(chosen) }
    LaunchedEffect(chosen) {
        if (chosen == applied) return@LaunchedEffect
        applied = chosen
        if (routes.first() !in link.homes.first().flatMap(FeatureHome::pages).filter(Page::listed).map { it.id } + HOME + SETTINGS) select(HOME)
    }
    LaunchedEffect(homes) {
        if (homes.isEmpty()) return@LaunchedEffect
        val pages = homes.flatMap(FeatureHome::pages).map { it.id }
        if (routes.removeAll { it.startsWith(MOD_PAGE) && it.substringBefore('/') !in pages } && routes.isEmpty()) routes.add(HOME)
    }
    val lifecycle = LocalLifecycleOwner.current
    LaunchedEffect(link, lifecycle) { lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) { link.feedback.collect { message = it } } }
    var lastMessage by remember { mutableStateOf("") }
    LaunchedEffect(message) {
        message?.let {
            lastMessage = it
            delay(CONFIRM_MILLIS)
            message = null
        }
    }
    var backProgress by remember { mutableFloatStateOf(0f) }
    PredictiveBackHandler(routes.size > 1 || routes.first() != HOME) { progress ->
        try {
            progress.collect { backProgress = it.progress }
            back()
        } finally {
            backProgress = 0f
        }
    }
    val route = routes.last()
    val atTab = routes.size == 1 && tabs.any { it.route == route }
    val rail = atTab && LocalConfiguration.current.screenWidthDp >= RAIL_FROM_DP
    CompositionLocalProvider(LocalConfirm provides { message = it }) {
        Row(Modifier.fillMaxSize().background(Duet.colors.background)) {
            if (rail) NavRail(tabs, route, select)
            Column(Modifier.weight(1f).fillMaxHeight()) {
                Box(
                    Modifier.weight(1f).fillMaxWidth().graphicsLayer {
                        scaleX = 1f - 0.1f * backProgress
                        scaleY = scaleX
                    }.then(
                        when {
                            rail -> Modifier.consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.Start))
                            atTab -> Modifier.consumeWindowInsets(WindowInsets.navigationBars)
                            else -> Modifier
                        },
                    ),
                ) {
                    AxisTransition(
                        route,
                        forward = { from, to ->
                            val fromTab = tabs.indexOfFirst { it.route == from }
                            val toTab = tabs.indexOfFirst { it.route == to }
                            when {
                                fromTab >= 0 && toTab >= 0 -> toTab > fromTab
                                toTab >= 0 -> false
                                fromTab >= 0 -> true
                                else -> to.startsWith(TEXT) || to == CHANGELOG || to.startsWith("$CHANGELOG/")
                            }
                        },
                    ) { shown ->
                        when {
                            shown == HOME -> tabState.SaveableStateProvider(shown) { HomeTab(link, resumeCount, open) }
                            shown == SETTINGS -> tabState.SaveableStateProvider(shown) { SettingsTab(link, resumeCount, open) }
                            shown == SHARING -> tabState.SaveableStateProvider(shown) { SharingScreen(link, resumeCount, open, back) }
                            shown == FilesFeature.FILES -> FilesScreen(link, resumeCount, back)
                            shown == ABOUT -> AboutScreen(open, back)
                            shown == CHANGELOG -> tabState.SaveableStateProvider(shown) { ChangelogScreen(null, open, back) }
                            shown.startsWith("$CHANGELOG/") -> ChangelogScreen(shown.removePrefix("$CHANGELOG/"), open, back)
                            shown == PERMISSIONS -> PermissionsScreen(link, resumeCount, back)
                            shown == HANDS_FREE -> HandsFreeScreen(link, back)
                            shown == DISCLOSURE -> DisclosureScreen(link, back)
                            shown.startsWith(TEXT) -> TextScreen(shown.removePrefix(TEXT), open, back)
                            else -> FeaturePageScreen(link, shown, open, if (routes.size > 1) back else null)
                        }
                    }
                    Appear(message != null, Modifier.align(Alignment.BottomCenter).navigationBarsPadding().padding(Space.l)) {
                        Surface(color = Duet.colors.text, shape = Shapes.medium, modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite }) {
                            StatusText(message ?: lastMessage, TypeScale.label, Duet.colors.background, Modifier.padding(horizontal = Space.l, vertical = Space.m))
                        }
                    }
                }
                if (atTab && !rail) BottomBar(tabs, route, select)
            }
        }
    }
    pairing?.let { request ->
        Dialog(onDismissRequest = { link.pairing.decide(false) }, properties = DialogProperties(dismissOnClickOutside = false)) {
            Surface(color = Duet.colors.surface, shape = Shapes.large) {
                Column(Modifier.padding(Space.xl), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                    Text(stringResource(R.string.ui_pair_with, request.pcName), style = TypeScale.title, modifier = Modifier.semantics { heading() })
                    Text(stringResource(R.string.ui_pair_check_code), style = TypeScale.body, color = Duet.colors.textMuted)
                    Text(
                        request.formattedCode,
                        style = TypeScale.mono.copy(fontSize = 34.sp, lineHeight = 1.2.em, letterSpacing = 0.12.em),
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.padding(vertical = Space.l),
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                        DuetButton(stringResource(R.string.ui_decline), ButtonStyle.Secondary, true, Modifier.weight(1f)) { link.pairing.decide(false) }
                        DuetButton(stringResource(R.string.ui_pair), ButtonStyle.Primary, true, Modifier.weight(1f)) { link.pairing.decide(true) }
                    }
                }
            }
        }
    }
}

@Composable
private fun BottomBar(tabs: List<Tab>, selected: String, select: (String) -> Unit) {
    Surface(color = Duet.colors.surface, modifier = Modifier.fillMaxWidth()) {
        Row(
            Modifier.fillMaxWidth().navigationBarsPadding().heightIn(min = Size.bar).padding(horizontal = Space.xs).selectableGroup(),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            tabs.forEach { tab -> TabItem(tab, tab.route == selected, select, Modifier.weight(1f)) }
        }
    }
}

@Composable
private fun NavRail(tabs: List<Tab>, selected: String, select: (String) -> Unit) {
    Surface(color = Duet.colors.surface, modifier = Modifier.fillMaxHeight()) {
        Column(
            Modifier
                .fillMaxHeight()
                .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Start + WindowInsetsSides.Vertical))
                .width(RAIL_WIDTH)
                .verticalScroll(rememberScrollState())
                .padding(vertical = Space.xs)
                .selectableGroup(),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            tabs.forEach { tab -> TabItem(tab, tab.route == selected, select, Modifier.fillMaxWidth()) }
        }
    }
}

@Composable
private fun TabItem(tab: Tab, chosen: Boolean, select: (String) -> Unit, modifier: Modifier) {
    val waiting = if (tab.badge > 0) pluralStringResource(R.plurals.ui_tab_waiting, tab.badge, tab.title, tab.badge) else ""
    val source = remember { MutableInteractionSource() }
    val pill by animateColorAsState(if (chosen) Duet.colors.accentSoft else Color.Transparent, motion(Motion.fast), label = "pill")
    val ink by animateColorAsState(if (chosen) Duet.colors.text else Duet.colors.textMuted, motion(Motion.fast), label = "ink")
    Column(
        modifier
            .pressFeedback(source, null)
            .clip(Shapes.medium)
            .selectable(chosen, interactionSource = source, indication = null, role = Role.Tab) { select(tab.route) }
            .semantics { if (tab.badge > 0) contentDescription = waiting }
            .padding(horizontal = Space.xs, vertical = Space.s),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(Space.xs),
    ) {
        Box(
            Modifier.clip(CircleShape).background(pill).padding(horizontal = Space.l, vertical = Space.xs),
            contentAlignment = Alignment.Center,
        ) {
            DuetIcon(tab.icon, null, tint = ink)
            if (tab.badge > 0) Box(Modifier.align(Alignment.TopEnd).padding(end = Space.xs).size(8.dp).background(Duet.colors.warning, CircleShape))
        }
        BasicText(
            tab.title,
            style = TypeScale.caption.copy(color = ink, fontWeight = if (chosen) FontWeight.Medium else FontWeight.Normal),
            maxLines = 1,
            autoSize = TextAutoSize.StepBased(minFontSize = 8.sp, maxFontSize = TypeScale.caption.fontSize),
        )
    }
}

@Composable
fun rememberExpanded(key: String): Pair<Boolean, (Boolean) -> Unit> {
    val prefs = LocalContext.current.getSharedPreferences("ui", Context.MODE_PRIVATE)
    var expanded by remember(key) { mutableStateOf(prefs.getBoolean("expanded.$key", false)) }
    return expanded to { value ->
        expanded = value
        prefs.edit { putBoolean("expanded.$key", value) }
    }
}

const val HOME = "home"
const val SETTINGS = "settings"
const val DISCLOSURE = "disclosure"
const val TEXT = "text:"
const val PERMISSIONS = "permissions"
const val HANDS_FREE = "handsfree"
private val SETTINGS_PAGES = setOf(SHARING, ABOUT, PERMISSIONS, HANDS_FREE)
private const val RAIL_FROM_DP = 600
private val RAIL_WIDTH = 88.dp
