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
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.app.NotificationManagerCompat
import androidx.core.net.toUri
import com.projectgraphite.duet.BuildConfig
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
    val connected = pc != null
    val setup = remember(resumeCount, adb) { SetupStatus.read(context, link) }
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { }

    Column(
        Modifier.fillMaxSize().background(Graphite.Paper).safeDrawingPadding().verticalScroll(rememberScrollState()).padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Column {
            Text("Duet", fontSize = 24.sp, fontWeight = FontWeight.SemiBold)
            Text(DeviceInfo.name(context), color = Graphite.Muted, fontSize = 14.sp)
        }

        Panel {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(8.dp).background(if (connected) Graphite.Live else Graphite.Wip, CircleShape))
                Spacer(Modifier.width(10.dp))
                Text(pc?.let { "Connected to ${it.name}" } ?: "Waiting for your PC on this Wi-Fi", fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
            }
            Text(streamDescription(stream.mode, stream.error, connected), color = Graphite.Muted, fontSize = 13.sp, modifier = Modifier.padding(top = 6.dp))
            Spacer(Modifier.size(14.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                PrimaryButton("Play audio on PC", connected && stream.mode != "audio", Modifier.weight(1f)) { link.requestStream("audio") }
                SecondaryButton("Mirror screen", connected && stream.mode != "screen", Modifier.weight(1f)) { link.requestStream("screen") }
            }
            if (stream.mode != "idle") {
                Spacer(Modifier.size(8.dp))
                SecondaryButton("Stop", true, Modifier.fillMaxWidth()) { link.requestStream("stop") }
            }
            Spacer(Modifier.size(8.dp))
            SecondaryButton("Send clipboard to PC", connected, Modifier.fillMaxWidth()) {
                val text = context.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(context)?.toString()
                val message = when {
                    text.isNullOrEmpty() -> "Your clipboard is empty"
                    link.sendClipboard(text) -> "Copied to your PC's clipboard"
                    else -> LinkService.NOT_CONNECTED
                }
                Toast.makeText(context, message, Toast.LENGTH_SHORT).show()
            }
        }

        Panel {
            Heading("Setup")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                ChecklistRow("Notifications", "Shows the connection, pairing requests and received files", setup.notifications, "Allow") {
                    permissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                }
            }
            ChecklistRow("Unrestricted battery", "Keeps Duet reachable while the screen is off", setup.unrestrictedBattery, "Allow") {
                context.startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:${context.packageName}".toUri()))
            }
            ChecklistRow("Notification access", "Lets Duet show your phone's notifications on the PC", setup.notificationAccess, "Open") {
                context.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
            }
            if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) {
                ChecklistRow("Storage", "Saves files from your PC to Downloads/Duet", setup.storage, "Allow") {
                    permissionLauncher.launch(Manifest.permission.WRITE_EXTERNAL_STORAGE)
                }
            }
            val developerOptions = setup.developerOptions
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
            ChecklistRow(
                "Auto-enable wireless debugging",
                if (adb.canEnable) "Granted. Duet turns wireless debugging back on when your PC needs it" else "Your PC grants this the first time it streams",
                adb.canEnable,
                null,
            ) { }
        }

        Panel {
            Heading("Settings")
            SettingRow("Stay available", "Lets your PC find this phone in the background", stayAvailable) { enabled ->
                link.preferences.setStayAvailable(enabled)
                if (enabled) LinkService.start(context) else LinkService.stop(context)
            }
            SettingRow("Mirror notifications", "Sends new notifications to your PC", mirrorNotifications) { link.preferences.setMirrorNotifications(it) }
            Text("Paired PCs", fontSize = 14.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 6.dp, bottom = 4.dp))
            if (pcs.isEmpty()) Text("None yet. Open Duet on your PC and choose Add a phone.", color = Graphite.Muted, fontSize = 13.sp)
            pcs.forEach { paired ->
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(paired.name, fontSize = 14.sp, modifier = Modifier.weight(1f))
                    TextButton(onClick = { link.forget(paired.id) }) { Text("Forget", color = Graphite.Danger) }
                }
            }
        }

        Text("Duet ${BuildConfig.VERSION_NAME} · Project Graphite", color = Graphite.Muted, fontSize = 12.sp, modifier = Modifier.align(Alignment.CenterHorizontally))
    }

    pairing?.let { request ->
        AlertDialog(
            onDismissRequest = { },
            containerColor = Graphite.Surface,
            title = { Text("Pair with ${request.pcName}?") },
            text = {
                Column {
                    Text("Check that your PC shows this code.", color = Graphite.Muted)
                    Text(request.formattedCode, fontFamily = FontFamily.Monospace, fontSize = 32.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 12.dp))
                }
            },
            confirmButton = { PrimaryButton("Pair", true) { link.decidePairing(true) } },
            dismissButton = { TextButton(onClick = { link.decidePairing(false) }) { Text("Decline", color = Graphite.Muted) } },
        )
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
    else -> "Open Duet on your PC. It finds this phone by name."
}

private data class SetupStatus(
    val notifications: Boolean,
    val unrestrictedBattery: Boolean,
    val notificationAccess: Boolean,
    val storage: Boolean,
    val developerOptions: Boolean,
) {
    companion object {
        fun read(context: Context, link: Link) = SetupStatus(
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
private fun Panel(content: @Composable () -> Unit) {
    Surface(color = Graphite.Surface, shape = MaterialTheme.shapes.medium, border = BorderStroke(1.dp, Graphite.Line), modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(horizontal = 18.dp, vertical = 16.dp)) { content() }
    }
}

@Composable
private fun Heading(text: String) = Text(text, fontSize = 15.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(bottom = 8.dp))

@Composable
private fun PrimaryButton(label: String, enabled: Boolean, modifier: Modifier = Modifier, onClick: () -> Unit) {
    Button(onClick = onClick, enabled = enabled, shape = MaterialTheme.shapes.small, contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp), modifier = modifier) {
        Text(label, fontWeight = FontWeight.SemiBold)
    }
}

@Composable
private fun SecondaryButton(label: String, enabled: Boolean, modifier: Modifier = Modifier, onClick: () -> Unit) {
    OutlinedButton(
        onClick = onClick, enabled = enabled, shape = MaterialTheme.shapes.small, border = BorderStroke(1.dp, Graphite.Line),
        contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp), modifier = modifier,
    ) {
        Text(label, color = if (enabled) Graphite.Ink else Graphite.Muted)
    }
}

@Composable
private fun ChecklistRow(title: String, detail: String, done: Boolean, action: String?, onAction: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(8.dp).background(if (done) Graphite.Live else Graphite.Line, CircleShape))
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(title, fontSize = 14.sp)
            Text(detail, color = Graphite.Muted, fontSize = 12.sp)
        }
        if (!done && action != null) TextButton(onClick = onAction) { Text(action, color = Graphite.Ink) }
    }
}

@Composable
private fun SettingRow(title: String, detail: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().padding(vertical = 6.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(title, fontSize = 14.sp)
            Text(detail, color = Graphite.Muted, fontSize = 12.sp)
        }
        Switch(
            checked = checked,
            onCheckedChange = onChange,
            colors = SwitchDefaults.colors(
                checkedTrackColor = Graphite.Ink, checkedThumbColor = Graphite.Paper,
                uncheckedTrackColor = Graphite.Line, uncheckedThumbColor = Graphite.Muted, uncheckedBorderColor = Color.Transparent,
            ),
        )
    }
}
