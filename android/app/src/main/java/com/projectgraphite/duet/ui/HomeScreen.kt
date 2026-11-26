package com.projectgraphite.duet.ui

import android.Manifest
import android.bluetooth.BluetoothAdapter
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import android.widget.Toast
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.wrapContentWidth
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.app.NotificationManagerCompat
import androidx.core.net.toUri
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.R
import com.projectgraphite.duet.link.DeviceInfo
import com.projectgraphite.duet.link.Link
import com.projectgraphite.duet.link.LinkService
import com.projectgraphite.duet.protocol.BluetoothState

@Composable
fun HomeScreen(link: Link, resumeCount: Int) {
    val context = LocalContext.current
    val pc by link.connectedPc.collectAsState()
    val stream by link.stream.collectAsState()
    val pairing by link.pendingPairing.collectAsState()
    val adb by link.wirelessDebugging.state.collectAsState()
    val stayAvailable by link.preferences.stayAvailable.collectAsState()
    val mirrorNotifications by link.preferences.mirrorNotifications.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val disconnected by link.preferences.disconnected.collectAsState()
    val overBluetooth by link.connectedOverBluetooth.collectAsState()
    val bluetooth by link.bluetooth.state.collectAsState()
    val pairedWithComputer by link.bluetooth.pairedWithComputer.collectAsState()
    val connected = pc != null
    val setup = remember(resumeCount, adb) { SetupStatus.read(context, link) }
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { }
    val essentialsLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { }
    LaunchedEffect(Unit) {
        val missing = buildList {
            if (!setup.nearbyDevices) addAll(NEARBY_DEVICES)
            if (!setup.notifications) add(Manifest.permission.POST_NOTIFICATIONS)
        }
        if (missing.isNotEmpty()) essentialsLauncher.launch(missing.toTypedArray())
    }

    Column(
        Modifier.fillMaxSize().background(Graphite.Paper).safeDrawingPadding().verticalScroll(rememberScrollState()).padding(horizontal = 20.dp, vertical = 24.dp),
        verticalArrangement = Arrangement.spacedBy(28.dp),
    ) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Image(painterResource(R.drawable.ic_duet_mark), contentDescription = null, modifier = Modifier.size(44.dp))
            Spacer(Modifier.width(14.dp))
            Column {
                Eyebrow("project graphite")
                Text("Duet", style = Graphite.PageTitle)
            }
        }

        Card {
            Row(verticalAlignment = Alignment.CenterVertically) {
                when {
                    disconnected -> Badge("Disconnected", Graphite.Muted)
                    connected -> Badge(if (overBluetooth) "Connected · Bluetooth" else "Connected · Wi-Fi", Graphite.Live)
                    else -> Badge("Waiting", Graphite.Wip)
                }
                Eyebrow(DeviceInfo.name(context), Modifier.weight(1f).padding(start = 12.dp).wrapContentWidth(Alignment.End))
            }
            Text((pc ?: pcs.singleOrNull())?.name ?: "Your PC", style = Graphite.Title, modifier = Modifier.padding(top = 16.dp))
            Text(
                if (disconnected) "Your PC won't reconnect until you press Connect here or on the PC." else streamDescription(stream.mode, stream.error, stream.via, connected),
                style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(top = 4.dp, bottom = 20.dp),
            )
            if (disconnected) {
                GraphiteButton("Connect", ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { link.connect() }
                return@Card
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                GraphiteButton("Play audio", ButtonStyle.Primary, connected && stream.mode != "audio" && stream.mode != "connecting", Modifier.weight(1f)) { link.requestStream("audio") }
                GraphiteButton("Mirror screen", ButtonStyle.Secondary, connected && stream.mode != "screen" && stream.mode != "connecting", Modifier.weight(1f)) { link.requestStream("screen") }
            }
            if (stream.mode != "idle") {
                Spacer(Modifier.size(8.dp))
                GraphiteButton("Stop streaming", ButtonStyle.Secondary, true, Modifier.fillMaxWidth()) { link.requestStream("stop") }
            }
            Spacer(Modifier.size(8.dp))
            GraphiteButton("Send clipboard to PC", ButtonStyle.Quiet, connected, Modifier.fillMaxWidth()) {
                val text = context.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(context)?.toString()
                val message = if (text.isNullOrEmpty()) "Your clipboard is empty" else link.sendClipboard(text).message
                Toast.makeText(context, message, Toast.LENGTH_SHORT).show()
            }
            if (pcs.isNotEmpty()) GraphiteButton("Disconnect", ButtonStyle.Quiet, true, Modifier.fillMaxWidth()) { link.disconnect() }
        }

        Column {
            SectionHeading("Setup", "What Duet needs on this phone")
            PanelRows(
                buildList {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) add {
                        ChecklistRow("Nearby devices", "Lets your PC find this phone on Wi-Fi and connect over Bluetooth", setup.nearbyDevices, "Allow") {
                            essentialsLauncher.launch(NEARBY_DEVICES.toTypedArray())
                        }
                    }
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) add {
                        ChecklistRow("Notifications", "Shows the connection, pairing requests and received files", setup.notifications, "Allow") {
                            permissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                        }
                    }
                    add {
                        ChecklistRow("Unrestricted battery", "Keeps Duet reachable while the screen is off", setup.unrestrictedBattery, "Allow") {
                            context.startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:${context.packageName}".toUri()))
                        }
                    }
                    add {
                        ChecklistRow("Notification access", "Lets Duet show your phone's notifications on the PC", setup.notificationAccess, "Open") {
                            context.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
                        }
                    }
                    if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) add {
                        ChecklistRow("Storage", "Saves files from your PC to Downloads/Duet", setup.storage, "Allow") {
                            permissionLauncher.launch(Manifest.permission.WRITE_EXTERNAL_STORAGE)
                        }
                    }
                },
            )
        }

        Column {
            SectionHeading("Connections", "Wi-Fi when both are on the same network, Bluetooth when they aren't")
            val developerOptions = setup.developerOptions
            PanelRows(
                listOf(
                    {
                        when {
                            bluetooth == BluetoothState.Unsupported -> ChecklistRow("Bluetooth", "This phone has no Bluetooth", false, null) { }
                            bluetooth == BluetoothState.Denied -> ChecklistRow("Bluetooth", "Allow Nearby devices first", false, null) { }
                            bluetooth == BluetoothState.Off -> ChecklistRow("Bluetooth", "Turn it on to connect without Wi-Fi", false, "Turn on") {
                                context.startActivity(Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE))
                            }
                            !pairedWithComputer -> ChecklistRow("Bluetooth", "Pair this phone with your PC in Bluetooth settings", false, "Open") {
                                context.startActivity(Intent(Settings.ACTION_BLUETOOTH_SETTINGS))
                            }
                            else -> ChecklistRow("Bluetooth", "Ready. Audio, notifications, clipboard and files work without Wi-Fi", true, null) { }
                        }
                    },
                    {
                        ChecklistRow(
                            "Wireless debugging",
                            when {
                                Build.VERSION.SDK_INT < Build.VERSION_CODES.R -> "Uncompressed audio and screen mirroring over Wi-Fi need Android 11 or later"
                                adb.wirelessDebugging -> "On. Your PC uses it for uncompressed audio and screen mirroring over Wi-Fi"
                                adb.canEnable -> "Duet turns it on when your PC streams"
                                !developerOptions -> "Turn on Developer options: Settings > About phone > Software information, tap Build number 7 times"
                                else -> "Turn it on in Developer options for uncompressed audio and screen mirroring over Wi-Fi"
                            },
                            adb.wirelessDebugging || adb.canEnable,
                            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) "Open" else null,
                        ) {
                            context.startActivity(Intent(if (developerOptions) Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS else Settings.ACTION_DEVICE_INFO_SETTINGS))
                        }
                    },
                ),
            )
        }

        Column {
            SectionHeading("Settings")
            PanelRows(
                listOf(
                    {
                        SettingRow("Stay available", "Lets your PC find this phone in the background", stayAvailable) { link.preferences.setStayAvailable(it) }
                    },
                    { SettingRow("Mirror notifications", "Sends new notifications to your PC", mirrorNotifications) { link.preferences.setMirrorNotifications(it) } },
                ),
            )
        }

        Column {
            SectionHeading("Paired PCs")
            if (pcs.isEmpty()) {
                Surface(color = Graphite.Paper, shape = Graphite.PanelShape, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
                    Text("None yet. Open Duet on your PC and pick this phone.", style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(16.dp))
                }
            } else {
                PanelRows(
                    pcs.map { paired ->
                        {
                            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                                Text(paired.name, style = Graphite.Body, modifier = Modifier.weight(1f))
                                GraphiteButton("Forget", ButtonStyle.Danger, true, compact = true) { link.forget(paired.id) }
                            }
                        }
                    },
                )
            }
        }

        Eyebrow("duet ${BuildConfig.VERSION_NAME} · project graphite", Modifier.align(Alignment.CenterHorizontally))
    }

    pairing?.let { request ->
        Dialog(onDismissRequest = { }, properties = DialogProperties(dismissOnBackPress = false, dismissOnClickOutside = false)) {
            Surface(color = Graphite.Surface, shape = Graphite.CardShape, border = BorderStroke(1.dp, Graphite.Line)) {
                Column(Modifier.padding(24.dp)) {
                    Eyebrow("pairing request")
                    Text("Pair with ${request.pcName}?", style = Graphite.Title, modifier = Modifier.padding(top = 6.dp))
                    Text("Check that your PC shows this code.", style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(top = 6.dp))
                    Text(
                        request.formattedCode,
                        fontFamily = FontFamily.Monospace, fontSize = 34.sp, fontWeight = FontWeight.SemiBold, letterSpacing = 0.12.em,
                        modifier = Modifier.padding(vertical = 20.dp),
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        GraphiteButton("Decline", ButtonStyle.Secondary, true, Modifier.weight(1f)) { link.decidePairing(false) }
                        GraphiteButton("Pair", ButtonStyle.Primary, true, Modifier.weight(1f)) { link.decidePairing(true) }
                    }
                }
            }
        }
    }
}

private fun streamDescription(mode: String, error: String?, via: String?, connected: Boolean) = when {
    error == "needs-adb-pairing" -> "Your PC needs the wireless debugging pairing code. Follow Set up streaming on the PC."
    error == "adb-unavailable" -> "Your PC couldn't reach this phone through wireless debugging."
    error == "engine-failed" -> "Streaming stopped unexpectedly."
    error == "needs-wifi" -> "Screen mirroring needs Wi-Fi or a USB cable."
    error == "bluetooth-unavailable" -> "Your PC couldn't open Bluetooth audio. Check this phone is paired with it in Bluetooth settings."
    mode == "audio" && via == "bluetooth" -> "Playing this phone's audio on your PC over Bluetooth"
    mode == "audio" -> "Playing this phone's audio on your PC"
    mode == "screen" -> "Mirroring this screen to your PC"
    mode == "connecting" -> "Connecting…"
    connected -> "Ready to stream"
    else -> "Open Duet on your PC. It finds this phone on Wi-Fi or over Bluetooth."
}

private val NEARBY_DEVICES = buildList {
    if (Build.VERSION.SDK_INT >= 37) add("android.permission.ACCESS_LOCAL_NETWORK")
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) add(Manifest.permission.BLUETOOTH_CONNECT)
}

private data class SetupStatus(
    val nearbyDevices: Boolean,
    val notifications: Boolean,
    val unrestrictedBattery: Boolean,
    val notificationAccess: Boolean,
    val storage: Boolean,
    val developerOptions: Boolean,
) {
    companion object {
        fun read(context: Context, link: Link) = SetupStatus(
            nearbyDevices = NEARBY_DEVICES.all { granted(context, it) },
            notifications = Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU || granted(context, Manifest.permission.POST_NOTIFICATIONS),
            unrestrictedBattery = context.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(context.packageName),
            notificationAccess = NotificationManagerCompat.getEnabledListenerPackages(context).contains(context.packageName),
            storage = granted(context, Manifest.permission.WRITE_EXTERNAL_STORAGE),
            developerOptions = link.wirelessDebugging.developerOptionsEnabled,
        )

        private fun granted(context: Context, permission: String) = context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED
    }
}

@Composable
private fun ChecklistRow(title: String, detail: String, done: Boolean, action: String?, onAction: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().semantics(mergeDescendants = true) { stateDescription = if (done) "Done" else "Not done" },
        verticalAlignment = Alignment.CenterVertically,
    ) {
        StateMark(done)
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(title, style = Graphite.Body)
            Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        if (!done && action != null) {
            Spacer(Modifier.width(12.dp))
            GraphiteButton(action, ButtonStyle.Secondary, true, compact = true, onClick = onAction)
        }
    }
}

@Composable
private fun SettingRow(title: String, detail: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(
        Modifier.fillMaxWidth().toggleable(value = checked, role = Role.Switch, onValueChange = onChange),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = Graphite.Body)
            Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        Spacer(Modifier.width(12.dp))
        GraphiteToggle(checked)
    }
}
