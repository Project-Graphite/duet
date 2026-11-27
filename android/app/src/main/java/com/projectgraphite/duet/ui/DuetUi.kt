package com.projectgraphite.duet.ui

import android.content.Context
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.ui.draw.clip
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.listSaver
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.runtime.toMutableStateList
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.content.edit
import com.projectgraphite.duet.core.link.Link
import kotlinx.coroutines.delay

@Composable
fun DuetUi(link: Link, resumeCount: Int, requested: String?, handled: () -> Unit) {
    val routes = rememberSaveable(saver = listSaver({ it.toList() }, { it.toMutableStateList() })) { mutableStateListOf(HOME) }
    var message by remember { mutableStateOf<String?>(null) }
    val pairing by link.pairing.pendingPairing.collectAsState()
    val open: (String) -> Unit = { routes.add(it) }
    val back: () -> Unit = { if (routes.size > 1) routes.removeAt(routes.lastIndex) }
    LaunchedEffect(requested) {
        requested?.let {
            val parent = it.substringBefore('/')
            if (parent != it && routes.last() != parent && routes.last() != it) routes.add(parent)
            if (routes.last() != it) routes.add(it)
            handled()
        }
    }
    LaunchedEffect(message) {
        if (message != null) {
            delay(CONFIRM_MILLIS)
            message = null
        }
    }
    BackHandler(routes.size > 1, back)
    CompositionLocalProvider(LocalConfirm provides { message = it }) {
        Box(Modifier.fillMaxSize().background(Graphite.Paper)) {
            val route = routes.last()
            when {
                route == HOME -> HomeScreen(link, resumeCount, open)
                route == SETTINGS -> SettingsScreen(link, resumeCount, open, back)
                route == ABOUT -> AboutScreen(open, back)
                route == DISCLOSURE -> DisclosureScreen(link, back)
                route.startsWith(TEXT) -> TextScreen(route.removePrefix(TEXT), back)
                else -> FeaturePageScreen(link, route, open, back)
            }
            message?.let {
                Surface(
                    color = Graphite.Ink,
                    shape = Graphite.FieldShape,
                    modifier = Modifier.align(Alignment.BottomCenter).safeDrawingPadding().padding(Graphite.Space6).semantics { liveRegion = LiveRegionMode.Polite },
                ) {
                    Text(it, style = Graphite.Small, color = Graphite.Paper, fontWeight = FontWeight.Medium, modifier = Modifier.padding(horizontal = Graphite.Space4, vertical = Graphite.Space3))
                }
            }
        }
    }
    pairing?.let { request ->
        Dialog(onDismissRequest = { link.pairing.decide(false) }, properties = DialogProperties(dismissOnClickOutside = false)) {
            Surface(color = Graphite.Surface, shape = Graphite.CardShape, border = BorderStroke(1.dp, Graphite.Line)) {
                Column(Modifier.padding(Graphite.Space6), verticalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                    Text("Pair with ${request.pcName}?", style = Graphite.Title, modifier = Modifier.semantics { heading() })
                    Text("Check that your PC shows this code.", style = Graphite.Body, color = Graphite.Muted)
                    Text(
                        request.formattedCode,
                        style = Graphite.Mono.copy(fontSize = 34.sp, lineHeight = 1.2.em, letterSpacing = 0.12.em),
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.padding(vertical = Graphite.Space4),
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                        GraphiteButton("Decline", ButtonStyle.Secondary, true, Modifier.weight(1f)) { link.pairing.decide(false) }
                        GraphiteButton("Pair", ButtonStyle.Primary, true, Modifier.weight(1f)) { link.pairing.decide(true) }
                    }
                }
            }
        }
    }
}

@Composable
fun PageScaffold(title: String?, back: (() -> Unit)?, header: (@Composable RowScope.() -> Unit)? = null, content: @Composable ColumnScope.() -> Unit) {
    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        Column(
            Modifier
                .widthIn(max = 640.dp)
                .fillMaxWidth()
                .safeDrawingPadding()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = Graphite.Space4, vertical = Graphite.Space4),
            verticalArrangement = Arrangement.spacedBy(Graphite.Space6),
        ) {
            ScreenHeader(title, back, header)
            content()
        }
    }
}

@Composable
fun ScreenHeader(title: String?, back: (() -> Unit)?, trailing: (@Composable RowScope.() -> Unit)? = null) {
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
        back?.let {
            Box(Modifier.size(48.dp).clip(CircleShape).clickable(role = Role.Button, onClickLabel = "Back", onClick = it).semantics { contentDescription = "Back" }, contentAlignment = Alignment.Center) {
                Chevron(90f, size = 24.dp, color = Graphite.Ink)
            }
            Spacer(Modifier.width(Graphite.Space1))
        }
        title?.let { Text(it, style = Graphite.Title, maxLines = 2, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f).semantics { heading() }) }
        trailing?.invoke(this)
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
const val ABOUT = "about"
const val DISCLOSURE = "disclosure"
const val TEXT = "text:"
private const val CONFIRM_MILLIS = 1_800L
