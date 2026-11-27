package com.projectgraphite.duet.ui

import android.Manifest
import android.app.Activity
import android.content.Intent
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.core.net.toUri
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.NEARBY_PERMISSIONS
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.protocol.BluetoothState
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.updates.UpdateRow
import com.projectgraphite.duet.feature.updates.UpdatesFeature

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
    val needs = rememberNeeds(link, resumeCount, homes)
    val paired = pcs.isNotEmpty()
    val connected = status.state == LinkState.Connected

    PageScaffold(null, null, header = {
        Image(painterResource(R.drawable.ic_duet_mark), contentDescription = null, modifier = Modifier.size(36.dp))
        Spacer(Modifier.width(Graphite.Space3))
        Text("Duet", style = Graphite.Title, modifier = Modifier.weight(1f).semantics { heading() })
        GraphiteButton("Settings", ButtonStyle.Quiet, true, compact = true) { open(SETTINGS) }
    }) {
        Card {
            StatusBadge(status.label, toneColor(statusTone(status.state)))
            when {
                !paired -> {
                    Text("Pair with your PC", style = Graphite.Title, modifier = Modifier.semantics { heading() })
                    if (needs.nearbyMissing) {
                        Step(1, "Allow nearby devices.")
                        NeedButton(needs, needs.nearby)
                    }
                    Step(if (needs.nearbyMissing) 2 else 1, "Open Duet on your PC and choose “${DeviceInfo.name(context)}”.")
                    Step(if (needs.nearbyMissing) 3 else 2, "Check the code matches, then tap Pair.")
                }
                else -> {
                    Text((pc ?: pcs.singleOrNull())?.name ?: "Your PC", style = Graphite.Title, modifier = Modifier.semantics { heading() })
                    status.detail?.let { Text(it, style = Graphite.Small, color = Graphite.Muted) }
                    if (status.state == LinkState.CouldNotConnect && needs.nearbyMissing) NeedButton(needs, needs.nearby)
                    when (status.state) {
                        LinkState.Connected -> GraphiteButton("Disconnect", ButtonStyle.Quiet, true, Modifier.fillMaxWidth()) { link.disconnect() }
                        LinkState.Disconnected -> GraphiteButton("Connect", ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { link.connect() }
                        else -> Unit
                    }
                }
            }
            homes.flatMap(FeatureHome::pages).firstOrNull { it.id == PC_PAGE }?.let { page -> NavRow(page.title, page.entry) { open(page.id) } }
        }

        update?.let { Card { UpdateRow(it) { open(ABOUT) } } }

        captureRequest?.let { WaitingCard(Waiting(it, HomeAction("Allow") { link.capture.allow() })) }
        if (disclosureWaiting > 0) WaitingCard(Waiting("Your PC is asking to share", HomeAction("Read and agree") { open(DISCLOSURE) }))
        homes.mapNotNull(FeatureHome::waiting).forEach { WaitingCard(it) }
        needs.wanted.forEach { need ->
            Card(accent = Graphite.Wip) {
                NeedRow(need.title, need.why, need.optional, needs.deniedNote(need), if (needs.denied(need)) "Open settings" else "Allow") { needs.answer(need) }
            }
        }

        if (connected && ongoing.isNotEmpty()) {
            Card(accent = Graphite.Live) {
                Text("Running now", style = Graphite.H3, modifier = Modifier.semantics { heading() })
                ongoing.forEach { running ->
                    running.describe(pc?.name ?: "your PC")?.let { text ->
                        Text(text, style = Graphite.Body)
                        ActionButton(HomeAction(running.stopLabel, done = "Stopped") { link.perform(Intent(running.stopAction)) }, ButtonStyle.Secondary, compact = true)
                    }
                }
            }
        }

        if (paired) {
            Column(verticalArrangement = Arrangement.spacedBy(Graphite.Space3)) {
                val pages = homes.flatMap(FeatureHome::pages).filter { it.id != PC_PAGE }
                pages.filter { it.badge > 0 }.forEach { page ->
                    Card(accent = Graphite.Wip) { NavRow(page.title, null, badge = { StatusBadge(page.entry, Graphite.Wip) }) { open(page.id) } }
                }
                homes.mapNotNull(FeatureHome::card).forEach { FeatureCardView(it, status.unavailable) }
                pages.filter { it.badge == 0 }.forEach { page -> Card { NavRow(page.title, page.entry) { open(page.id) } } }
            }
        }

        val setup = needs.setup.filter { !it.optional }
        if (paired && setup.isNotEmpty()) {
            Column {
                SectionTitle("Finish setting up")
                CardRows(setup.map { need -> { NeedRow(need.title, need.why, false, needs.deniedNote(need), needs.label(need)) { needs.answer(need) } } })
            }
        }
    }
}

fun statusTone(state: LinkState) = when (state) {
    LinkState.Connected -> Tone.Live
    LinkState.Waiting, LinkState.Connecting, LinkState.Pairing, LinkState.Reconnecting -> Tone.Waiting
    LinkState.CouldNotConnect -> Tone.Trouble
    LinkState.NotPaired, LinkState.Disconnected, LinkState.Stopped -> Tone.Calm
}

@Composable
private fun FeatureCardView(card: FeatureCard, linkReason: String?) {
    Card {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(card.title, style = Graphite.H3, modifier = Modifier.weight(1f).semantics { heading() })
            StatusBadge(card.state, toneColor(card.tone))
        }
        card.detail?.let { Text(it, style = Graphite.Small, color = if (card.tone == Tone.Trouble) Graphite.Ink else Graphite.Muted) }
        if (card.actions.isNotEmpty()) {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(Graphite.Space2)) {
                card.actions.forEachIndexed { index, action ->
                    ActionButton(action, if (index == 0) ButtonStyle.Secondary else ButtonStyle.Quiet, Modifier.weight(1f), showReason = false)
                }
            }
            card.actions.firstNotNullOfOrNull { it.unavailable }?.takeIf { it != linkReason }?.let { Text(it, style = Graphite.Small, color = Graphite.Muted) }
        }
    }
}

@Composable
private fun WaitingCard(waiting: Waiting) {
    Card(accent = Graphite.Wip) {
        StatusBadge("Waiting for you", Graphite.Wip)
        Text(waiting.title, style = Graphite.H3, modifier = Modifier.semantics { heading() })
        ActionButton(waiting.action, ButtonStyle.Primary)
    }
}

@Composable
private fun Step(number: Int, text: String) {
    Row(verticalAlignment = Alignment.Top) {
        Box(Modifier.size(28.dp).background(Graphite.LineSoft, CircleShape), contentAlignment = Alignment.Center) {
            Text("$number", style = Graphite.Small, fontWeight = FontWeight.SemiBold)
        }
        Spacer(Modifier.width(Graphite.Space3))
        Text(text, style = Graphite.Body, modifier = Modifier.weight(1f).padding(top = 2.dp))
    }
}

@Composable
private fun NeedButton(needs: Needs, need: Need) {
    Column(Modifier.padding(start = 40.dp), verticalArrangement = Arrangement.spacedBy(Graphite.Space1)) {
        needs.deniedNote(need)?.let { Text(it, style = Graphite.Small, color = Graphite.Ink) }
        GraphiteButton(needs.label(need), ButtonStyle.Primary, true, description = "${needs.label(need)}: ${need.title}") { needs.answer(need) }
    }
}

class Needs(
    val nearby: Need,
    val all: List<Need>,
    val missing: List<Need>,
    val denied: (Need) -> Boolean,
    val answer: (Need) -> Unit,
) {
    val nearbyMissing get() = nearby in missing
    val wanted get() = missing.filter { it.wanted }
    val setup get() = missing.filter { it !== nearby && !it.wanted && (!it.onFirstUse || denied(it)) }

    fun label(need: Need) = if (need.permissions.isNotEmpty() && !denied(need)) "Allow" else need.label

    fun deniedNote(need: Need) = if (denied(need)) "Allow it in Settings › Permissions." else null
}

@Composable
fun rememberNeeds(link: Link, resumeCount: Int, homes: List<FeatureHome>): Needs {
    val context = LocalContext.current
    val bluetooth by link.bluetooth.state.collectAsState()
    val pairedWithComputer by link.bluetooth.pairedWithComputer.collectAsState()
    var answered by remember { mutableIntStateOf(0) }
    val permissions = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { results ->
        results.forEach { (permission, granted) ->
            if (granted || !(context as Activity).shouldShowRequestPermissionRationale(permission)) link.preferences.flag("denied.$permission", false).set(!granted)
        }
        answered++
        link.refresh()
    }
    val denied = { need: Need -> need.permissions.any { link.preferences.flag("denied.$it", false).state.value } }
    val answer = { need: Need ->
        if (need.permissions.isEmpty() || denied(need)) context.startActivity(need.open(context)) else permissions.launch(need.permissions.toTypedArray())
    }
    val nearby = remember { Need("Nearby devices", "Lets your PC find this phone.", NEARBY_PERMISSIONS) }
    val all = listOfNotNull(
        nearby,
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) Need("Notifications", "Shows what Duet is doing.", listOf(Manifest.permission.POST_NOTIFICATIONS)) else null,
        Need(
            "Unrestricted battery",
            "Keeps Duet reachable while the screen is off.",
            label = "Allow",
            granted = { it.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(it.packageName) },
            open = { Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:${it.packageName}".toUri()) },
        ),
        Need(
            "Bluetooth",
            "Connects without Wi-Fi.",
            optional = true,
            label = "Bluetooth settings",
            granted = { bluetooth != BluetoothState.Off && (bluetooth != BluetoothState.Ready || pairedWithComputer) },
            open = { Intent(Settings.ACTION_BLUETOOTH_SETTINGS) },
        ),
    ) + homes.flatMap(FeatureHome::needs)
    val missing = remember(resumeCount, answered, homes, bluetooth, pairedWithComputer) { all.filterNot { it.granted(context) } }
    val asking = missing.filter { it.wanted && it.permissions.isNotEmpty() && !denied(it) }
    LaunchedEffect(asking.map(Need::title)) {
        if (asking.isNotEmpty()) permissions.launch(asking.flatMap(Need::permissions).toTypedArray())
    }
    return Needs(nearby, all, missing, denied, answer)
}

const val PC_PAGE = "pc"

