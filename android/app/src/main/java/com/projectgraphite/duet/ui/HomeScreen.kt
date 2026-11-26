package com.projectgraphite.duet.ui

import android.Manifest
import android.bluetooth.BluetoothAdapter
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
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
import androidx.core.net.toUri
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.HomeSlot
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.protocol.BluetoothState

@Composable
fun HomeScreen(link: Link, resumeCount: Int) {
    val context = LocalContext.current
    val pc by link.connectedPc.collectAsState()
    val pairing by link.pairing.pendingPairing.collectAsState()
    val stayAvailable by link.preferences.stayAvailable.state.collectAsState()
    val pcs by link.trust.pcs.collectAsState()
    val disconnected by link.preferences.disconnected.state.collectAsState()
    val overBluetooth by link.connectedOverBluetooth.collectAsState()
    val bluetooth by link.bluetooth.state.collectAsState()
    val pairedWithComputer by link.bluetooth.pairedWithComputer.collectAsState()
    val connected = pc != null
    val setup = remember(resumeCount) { SetupStatus.read(context) }
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { }
    val essentialsLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { }
    fun featureRows(slot: HomeSlot) = link.features.flatMap { it.homeRows(slot, connected, resumeCount) }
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
                if (disconnected) "Your PC won't reconnect until you press Connect here or on the PC."
                else link.features.mapNotNull { it.cardStatus(connected) }.firstOrNull() ?: "Open Duet on your PC. It finds this phone on Wi-Fi or over Bluetooth.",
                style = Graphite.Small, color = Graphite.Muted, modifier = Modifier.padding(top = 4.dp, bottom = 20.dp),
            )
            if (disconnected) {
                GraphiteButton("Connect", ButtonStyle.Primary, true, Modifier.fillMaxWidth()) { link.connect() }
                return@Card
            }
            featureRows(HomeSlot.Card).forEach { it() }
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
                    addAll(featureRows(HomeSlot.Setup))
                },
            )
        }

        Column {
            SectionHeading("Connections", "Wi-Fi when both are on the same network, Bluetooth when they aren't")
            PanelRows(
                buildList {
                    add {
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
                    }
                    addAll(featureRows(HomeSlot.Connections))
                },
            )
        }

        Column {
            SectionHeading("Settings")
            PanelRows(
                buildList {
                    add {
                        SettingRow("Stay available", "Lets your PC find this phone in the background", stayAvailable) { link.preferences.stayAvailable.set(it) }
                    }
                    addAll(featureRows(HomeSlot.Settings))
                },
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
                        GraphiteButton("Decline", ButtonStyle.Secondary, true, Modifier.weight(1f)) { link.pairing.decide(false) }
                        GraphiteButton("Pair", ButtonStyle.Primary, true, Modifier.weight(1f)) { link.pairing.decide(true) }
                    }
                }
            }
        }
    }
}

private val NEARBY_DEVICES = buildList {
    if (Build.VERSION.SDK_INT >= 37) add("android.permission.ACCESS_LOCAL_NETWORK")
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) add(Manifest.permission.BLUETOOTH_CONNECT)
}

private data class SetupStatus(
    val nearbyDevices: Boolean,
    val notifications: Boolean,
    val unrestrictedBattery: Boolean,
) {
    companion object {
        fun read(context: Context) = SetupStatus(
            nearbyDevices = NEARBY_DEVICES.all { granted(context, it) },
            notifications = Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU || granted(context, Manifest.permission.POST_NOTIFICATIONS),
            unrestrictedBattery = context.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(context.packageName),
        )

        private fun granted(context: Context, permission: String) = context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED
    }
}
