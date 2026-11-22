package com.projectgraphite.duet.ui

import android.Manifest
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
import androidx.compose.foundation.rememberScrollState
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
    val connected = pc != null
    val setup = remember(resumeCount, adb) { SetupStatus.read(context, link) }
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { }
    val essentialsLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { }
    LaunchedEffect(Unit) {
        val missing = buildList {
            if (!setup.localNetwork) add(LOCAL_NETWORK)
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
                    connected -> Badge("Connected", Graphite.Live)
                    else -> Badge("Waiting", Graphite.Wip)
                }
                Spacer(Modifier.weight(1f))
                Eyebrow(DeviceInfo.name(context))
            }
            Text(if (disconnected) "Disconnected" else pc?.name ?: "Your PC", style = Graphite.Title, modifier = Modifier.padding(top = 16.dp))
            Text(
                if (disconnected) "Duet stays off until you connect again, from here or from your PC." else streamDescription(stream.mode, stream.error, connected),
                style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(top = 4.dp, bottom = 20.dp),
            )
            if (disconnected) {
                GraphiteButton("Connect", ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { link.connect() }
                return@Card
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                GraphiteButton("Play audio", ButtonStyle.Primary, connected && stream.mode != "audio", Modifier.weight(1f)) { link.requestStream("audio") }
                GraphiteButton("Mirror screen", ButtonStyle.Secondary, connected && stream.mode != "screen", Modifier.weight(1f)) { link.requestStream("screen") }
            }
            if (stream.mode != "idle") {
                Spacer(Modifier.size(8.dp))
                GraphiteButton("Stop streaming", ButtonStyle.Secondary, true, Modifier.fillMaxWidth()) { link.requestStream("stop") }
            }
            Spacer(Modifier.size(8.dp))
            GraphiteButton("Send clipboard to PC", ButtonStyle.Quiet, connected, Modifier.fillMaxWidth()) {
                val text = context.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(context)?.toString()
                val message = when {
                    text.isNullOrEmpty() -> "Your clipboard is empty"
                    link.sendClipboard(text) -> "Copied to your PC's clipboard"
                    else -> LinkService.NOT_CONNECTED
                }
                Toast.makeText(context, message, Toast.LENGTH_SHORT).show()
            }
            GraphiteButton("Disconnect", ButtonStyle.Quiet, true, Modifier.fillMaxWidth()) { link.disconnect() }
        }

        Column {
            SectionHeading("Setup", "What Duet needs on this phone")
            val developerOptions = setup.developerOptions
            PanelRows(
                buildList {
                    if (Build.VERSION.SDK_INT >= LOCAL_NETWORK_SDK) add {
                        ChecklistRow("Local network", "Lets your PC find and connect to this phone on your Wi-Fi", setup.localNetwork, "Allow") {
                            permissionLauncher.launch(LOCAL_NETWORK)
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
                    add {
                        ChecklistRow(
                            "Wireless debugging",
                            when {
                                Build.VERSION.SDK_INT < Build.VERSION_CODES.R -> "Audio and screen streaming need Android 11 or later"
                                !developerOptions -> "Turn on Developer options: Settings > About phone > Software information, tap Build number 7 times"
                                adb.wirelessDebugging -> "On. Your PC streams audio and screen through it"
                                else -> "Turn it on in Developer options to stream audio and screen"
                            },
                            adb.wirelessDebugging,
                            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) "Open" else null,
                        ) {
                            context.startActivity(Intent(if (developerOptions) Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS else Settings.ACTION_DEVICE_INFO_SETTINGS))
                        }
                    }
                    add {
                        ChecklistRow(
                            "Auto-enable wireless debugging",
                            if (adb.canEnable) "Granted. Duet turns wireless debugging back on when your PC needs it" else "Your PC grants this the first time it streams",
                            adb.canEnable,
                            null,
                        ) { }
                    }
                },
            )
        }

        Column {
            SectionHeading("Settings")
            PanelRows(
                listOf(
                    {
                        SettingRow("Stay available", "Lets your PC find this phone in the background", stayAvailable) { enabled ->
                            link.preferences.setStayAvailable(enabled)
                            if (enabled) LinkService.start(context) else LinkService.stop(context)
                        }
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

private fun streamDescription(mode: String, error: String?, connected: Boolean) = when {
    error == "needs-adb-pairing" -> "Your PC needs the wireless debugging pairing code. Follow Set up streaming on the PC."
    error == "adb-unavailable" -> "Your PC couldn't reach this phone through wireless debugging."
    error == "engine-failed" -> "Streaming stopped unexpectedly."
    mode == "audio" -> "Playing this phone's audio on your PC"
    mode == "screen" -> "Mirroring this screen to your PC"
    mode == "connecting" -> "Connecting…"
    connected -> "Ready to stream"
    else -> "Open Duet on your PC on this Wi-Fi. It finds this phone by name."
}

private const val LOCAL_NETWORK = "android.permission.ACCESS_LOCAL_NETWORK"
private const val LOCAL_NETWORK_SDK = 37

private data class SetupStatus(
    val localNetwork: Boolean,
    val notifications: Boolean,
    val unrestrictedBattery: Boolean,
    val notificationAccess: Boolean,
    val storage: Boolean,
    val developerOptions: Boolean,
) {
    companion object {
        fun read(context: Context, link: Link) = SetupStatus(
            localNetwork = Build.VERSION.SDK_INT < LOCAL_NETWORK_SDK || granted(context, LOCAL_NETWORK),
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
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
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
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, style = Graphite.Body)
            Text(detail, style = Graphite.Small, color = Graphite.Muted)
        }
        Spacer(Modifier.width(12.dp))
        GraphiteToggle(checked, onChange)
    }
}
