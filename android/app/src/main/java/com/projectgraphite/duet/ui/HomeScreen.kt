package com.projectgraphite.duet.ui

import android.Manifest
import android.app.Activity
import android.bluetooth.BluetoothAdapter
import android.content.Intent
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.net.toUri
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Extra
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Waiting
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.protocol.BluetoothState
import kotlinx.coroutines.flow.combine

@Composable
fun HomeScreen(link: Link, resumeCount: Int) {
    val context = LocalContext.current
    val pc by link.connectedPc.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val pairing by link.pairing.pendingPairing.collectAsState()
    val disconnected by link.preferences.disconnected.state.collectAsState()
    val overBluetooth by link.connectedOverBluetooth.collectAsState()
    val bluetooth by link.bluetooth.state.collectAsState()
    val pairedWithComputer by link.bluetooth.pairedWithComputer.collectAsState()
    val captureRequest by link.capture.waiting.collectAsState()
    val ongoing by link.ongoing.collectAsState(emptyList())
    val homes by remember { combine(link.features.map { it.home }) { it.toList() } }.collectAsState(emptyList())
    var answered by remember { mutableIntStateOf(0) }
    val permissions = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { results ->
        results.forEach { (permission, granted) ->
            if (granted || !(context as Activity).shouldShowRequestPermissionRationale(permission)) link.preferences.flag("denied.$permission", false).set(!granted)
        }
        answered++
    }
    fun denied(need: Need) = need.permissions.any { link.preferences.flag("denied.$it", false).state.value }
    fun answer(need: Need) {
        if (need.permissions.isEmpty() || denied(need)) context.startActivity(need.open(context)) else permissions.launch(need.permissions.toTypedArray())
    }

    val nearby = remember { Need("Nearby devices", "Lets your PC find this phone on Wi-Fi and connect over Bluetooth.", NEARBY_DEVICES) }
    val linkNeeds = listOfNotNull(
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) Need("Notifications", "Shows that Duet is connected, pairing requests and the files you receive.", listOf(Manifest.permission.POST_NOTIFICATIONS)) else null,
        Need(
            "Unrestricted battery",
            "Keeps Duet reachable while the screen is off.",
            label = "Allow",
            granted = { it.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(it.packageName) },
            open = { Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:${it.packageName}".toUri()) },
        ),
        when {
            bluetooth == BluetoothState.Off -> Need(
                "Bluetooth", "Lets your PC connect when you're not on the same Wi-Fi.", optional = true, label = "Turn on",
                granted = { false }, open = { Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE) },
            )
            bluetooth == BluetoothState.Ready && !pairedWithComputer -> Need(
                "Bluetooth", "Lets your PC connect when you're not on the same Wi-Fi. Pair this phone with your PC in Bluetooth settings.", optional = true,
                label = "Bluetooth settings", granted = { false }, open = { Intent(Settings.ACTION_BLUETOOTH_SETTINGS) },
            )
            else -> null
        },
    )
    val missing = remember(resumeCount, answered, homes, bluetooth, pairedWithComputer) {
        (listOf(nearby) + linkNeeds + homes.flatMap(FeatureHome::needs)).filterNot { it.granted(context) }
    }
    val wanted = missing.filter { it.wanted }
    val askNow = wanted.filter { it.permissions.isNotEmpty() && !denied(it) }
    LaunchedEffect(askNow.map(Need::title)) {
        if (askNow.isNotEmpty()) permissions.launch(askNow.flatMap(Need::permissions).toTypedArray())
    }
    val nearbyMissing = nearby in missing
    val current = pc
    val setup = missing.filter { (it !== nearby || current != null) && !it.wanted && (!it.onFirstUse || denied(it)) }
    val paired = pcs.isNotEmpty()
    val extras = homes.flatMap(FeatureHome::extras)

    Box(Modifier.fillMaxSize().background(Graphite.Paper), contentAlignment = Alignment.TopCenter) {
        Column(
            Modifier
                .widthIn(max = 640.dp)
                .fillMaxWidth()
                .safeDrawingPadding()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = Graphite.Space4, vertical = Graphite.Space6),
            verticalArrangement = Arrangement.spacedBy(Graphite.Space8),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Image(painterResource(R.drawable.ic_duet_mark), contentDescription = null, modifier = Modifier.size(40.dp))
                Spacer(Modifier.width(Graphite.Space3))
                Text("Duet", style = Graphite.Title, modifier = Modifier.semantics { heading() })
            }

            Column(verticalArrangement = Arrangement.spacedBy(Graphite.Space3)) {
                Card {
                    when {
                        !paired -> {
                            StatusBadge("Not paired", Graphite.Muted)
                            Text("Pair with your PC", style = Graphite.Title, modifier = Modifier.semantics { heading() })
                            Text("Your PC and this phone need to be on the same Wi-Fi, or paired over Bluetooth.", style = Graphite.Small, color = Graphite.Muted)
                            var step = 1
                            if (nearbyMissing) {
                                Step(step++, "Let Duet find nearby devices, so your PC can see this phone.")
                                PermissionStep(nearby, denied(nearby)) { answer(nearby) }
                            }
                            Step(step++, "Open Duet on your PC and choose “${DeviceInfo.name(context)}”.")
                            Step(step, "Check that both screens show the same code, then tap Pair.")
                        }
                        disconnected -> {
                            StatusBadge("Disconnected", Graphite.Muted)
                            PcName((pcs.singleOrNull())?.name ?: "Your PC")
                            Text("Disconnected. Tap Connect when you want your PC back.", style = Graphite.Body, color = Graphite.Muted)
                            GraphiteButton("Connect", ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { link.connect() }
                        }
                        current != null -> {
                            StatusBadge(if (overBluetooth) "Connected · Bluetooth" else "Connected · Wi-Fi", Graphite.Live)
                            PcName(current.name)
                            Text(
                                if (overBluetooth) "Connected over Bluetooth. Anything that needs Wi-Fi says so below."
                                else "Ready. Start something below or from your PC.",
                                style = Graphite.Body, color = Graphite.Muted,
                            )
                            GraphiteButton("Disconnect", ButtonStyle.Quiet, true, Modifier.fillMaxWidth()) { link.disconnect() }
                        }
                        else -> {
                            StatusBadge("Waiting", Graphite.Wip)
                            PcName((pcs.singleOrNull())?.name ?: "Your PC")
                            Text("Waiting for your PC. Open Duet on it, and keep both on the same Wi-Fi or turn on Bluetooth.", style = Graphite.Body, color = Graphite.Muted)
                            if (nearbyMissing) PermissionStep(nearby, denied(nearby)) { answer(nearby) }
                            GraphiteButton("Disconnect", ButtonStyle.Quiet, true, Modifier.fillMaxWidth()) { link.disconnect() }
                        }
                    }
                }

                captureRequest?.let { WaitingCard(Waiting(it, "Android asks before sharing. Tap Allow, then confirm on the next screen.", HomeAction("Allow") { link.capture.allow() })) }
                homes.mapNotNull(FeatureHome::waiting).forEach { WaitingCard(it) }
                wanted.forEach { need ->
                    Card(accent = Graphite.Wip) {
                        StatusBadge("Waiting for you", Graphite.Wip)
                        NeedRow(need.title, need.why, need.optional, deniedNote(need, denied(need)), if (denied(need)) "Open settings" else "Allow") { answer(need) }
                    }
                }

                if (ongoing.isNotEmpty()) {
                    Card(accent = Graphite.Live) {
                        Text("Running now", style = Graphite.H3, modifier = Modifier.semantics { heading() })
                        ongoing.forEach { running ->
                            running.describe(current?.name ?: "your PC")?.let { text ->
                                ItemRow(text, null, badge = { StatusBadge("On", Graphite.Live) }) {
                                    GraphiteButton(running.stopLabel, ButtonStyle.Secondary, true, Modifier.fillMaxWidth()) { link.perform(Intent(running.stopAction)) }
                                }
                            }
                        }
                    }
                }
            }

            if (paired) {
                Column(verticalArrangement = Arrangement.spacedBy(Graphite.Space3)) {
                    SectionTitle("What you can do")
                    homes.mapNotNull(FeatureHome::card).forEach { FeatureCardView(it) }
                }
            }

            if (paired && setup.isNotEmpty()) {
                Column {
                    SectionTitle("Finish setting up", "Each one makes Duet work better on this phone.")
                    CardRows(
                        setup.map { need ->
                            { NeedRow(need.title, need.why, need.optional, deniedNote(need, denied(need)), if (need.permissions.isNotEmpty() && !denied(need)) "Allow" else need.label) { answer(need) } }
                        },
                    )
                }
            }

            if (paired && extras.isNotEmpty()) {
                Column {
                    SectionTitle("Hands-free extras", "Optional. Duet works without these.")
                    Card {
                        Text(
                            "Duet on your PC sets these up once, with the phone plugged in by USB cable. After that you can unplug it.",
                            style = Graphite.Small, color = Graphite.Muted,
                        )
                        extras.forEachIndexed { index, extra ->
                            if (index > 0) HorizontalDivider(color = Graphite.LineSoft, thickness = 1.dp)
                            ExtraRow(extra)
                        }
                    }
                }
            }

            Column {
                SectionTitle("This phone", DeviceInfo.name(context))
                Card {
                    val stayAvailable by link.preferences.stayAvailable.state.collectAsState()
                    ToggleRow("Stay available", "Lets your PC find this phone even when Duet is closed.", stayAvailable) { link.preferences.stayAvailable.set(it) }
                    HorizontalDivider(color = Graphite.LineSoft, thickness = 1.dp)
                    Text("Paired PCs", style = Graphite.H3, modifier = Modifier.semantics { heading() })
                    if (pcs.isEmpty()) EmptyState("None yet", "Pair with your PC above.")
                    pcs.forEach { paired ->
                        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                            Text(paired.name, style = Graphite.Body, modifier = Modifier.weight(1f))
                            GraphiteButton("Forget", ButtonStyle.Danger, true, compact = true, description = "Forget ${paired.name}") { link.forget(paired.id) }
                        }
                    }
                }
            }

            Eyebrow("duet ${BuildConfig.VERSION_NAME} · project graphite", Modifier.align(Alignment.CenterHorizontally))
        }
    }

    pairing?.let { request ->
        Dialog(onDismissRequest = { }, properties = DialogProperties(dismissOnBackPress = false, dismissOnClickOutside = false)) {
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
private fun PcName(name: String) = Text(name, style = Graphite.Title, modifier = Modifier.semantics { heading() })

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
private fun PermissionStep(need: Need, denied: Boolean, onClick: () -> Unit) {
    Column(Modifier.padding(start = 40.dp), verticalArrangement = Arrangement.spacedBy(Graphite.Space1)) {
        deniedNote(need, denied)?.let { Text(it, style = Graphite.Small, color = Graphite.Ink) }
        GraphiteButton(if (denied) "Open settings" else "Allow", ButtonStyle.Primary, true, description = "${if (denied) "Open settings" else "Allow"}: ${need.title}", onClick = onClick)
    }
}

private fun deniedNote(need: Need, denied: Boolean) =
    if (denied) "Duet can't ask again. Open settings, tap Permissions and allow ${need.title.lowercase()}." else null

@Composable
private fun WaitingCard(waiting: Waiting) {
    Card(accent = Graphite.Wip) {
        StatusBadge("Waiting for you", Graphite.Wip)
        Text(waiting.title, style = Graphite.H3, modifier = Modifier.semantics { heading() })
        Text(waiting.detail, style = Graphite.Small, color = Graphite.Muted)
        ActionButton(waiting.action, ButtonStyle.Primary)
    }
}

@Composable
private fun FeatureCardView(card: FeatureCard) {
    var expanded by rememberSaveable(card.title) { mutableStateOf(false) }
    Card {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(card.title, style = Graphite.H3, modifier = Modifier.weight(1f).semantics { heading() })
            if (card.trouble) StatusBadge("Didn't work", Graphite.Danger)
        }
        Text(card.status, style = Graphite.Small, color = if (card.trouble) Graphite.Ink else Graphite.Muted)
        card.action?.let { ActionButton(it, ButtonStyle.Secondary) }
        if (card.settings.isNotEmpty()) {
            Expander("${card.title} settings", expanded) { expanded = !expanded }
            if (expanded) card.settings.forEach { setting ->
                val checked by setting.preference.state.collectAsState()
                ToggleRow(setting.title, setting.detail, checked) { setting.preference.set(it) }
            }
        }
    }
}

@Composable
private fun ExtraRow(extra: Extra) {
    ItemRow(
        extra.title, extra.gives,
        badge = {
            when (extra.state) {
                ExtraState.On -> StatusBadge("On", Graphite.Live)
                ExtraState.Off -> StatusBadge("Off", Graphite.Muted)
                ExtraState.Reset -> StatusBadge("Turned off", Graphite.Wip)
            }
        },
    ) {
        if (extra.state == ExtraState.Reset) Text("This was turned off after setup, often by an Android update. Duet on your PC can turn it back on.", style = Graphite.Small, color = Graphite.Ink)
        extra.note?.let { Text(it, style = Graphite.Small, color = Graphite.Muted) }
        extra.action?.let { GraphiteButton(it.label, ButtonStyle.Secondary, true, compact = true, description = "${it.label}: ${extra.title}", onClick = it.run) }
    }
}

private val NEARBY_DEVICES = buildList {
    if (Build.VERSION.SDK_INT >= 37) add("android.permission.ACCESS_LOCAL_NETWORK")
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) add(Manifest.permission.BLUETOOTH_CONNECT)
}
