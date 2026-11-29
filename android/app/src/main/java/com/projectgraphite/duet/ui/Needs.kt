package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import android.Manifest
import android.app.Activity
import android.content.Intent
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.core.net.toUri
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.NEARBY_PERMISSIONS
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.protocol.BluetoothState

class Needs(
    val nearby: Need,
    val all: List<Need>,
    val missing: List<Need>,
    val denied: (Need) -> Boolean,
    val answer: (Need) -> Unit,
) {
    val nearbyMissing get() = nearby in missing
    val wanted get() = missing.filter { it.wanted }

    fun pending(needs: List<Need>) = needs.filter { it in missing && (!it.onFirstUse || denied(it)) }

    fun label(need: Need) = if (need.permissions.isNotEmpty() && !denied(need)) "Allow" else need.label

    fun longLabel(need: Need) = if (label(need) == "Allow") "Allow ${need.title.lowercase()}" else need.label

    fun hint(list: List<Need>) = "Android won't ask again. Choose Open settings, then Permissions.".takeIf { list.any(denied) }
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
    val all = remember(homes, bluetooth, pairedWithComputer) { listOfNotNull(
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
    ) + homes.flatMap(FeatureHome::needs) }
    val missing = remember(resumeCount, answered, all) { all.filterNot { it.granted(context) } }
    val asking = missing.filter { it.wanted && it.permissions.isNotEmpty() && !denied(it) }
    LaunchedEffect(asking.map(Need::title)) {
        if (asking.isNotEmpty()) permissions.launch(asking.flatMap(Need::permissions).toTypedArray())
    }
    return Needs(nearby, all, missing, denied, answer)
}
