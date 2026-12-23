package com.projectgraphite.duet.ui

import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.PowerManager
import android.os.SystemClock
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.core.net.toUri
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.NEARBY_PERMISSIONS
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.link.Link
import com.projectgraphite.duet.core.protocol.BluetoothState

fun deniedForGood(explainedBefore: Boolean, explainsNow: Boolean, answeredInMillis: Long) = !explainsNow && (explainedBefore || answeredInMillis < INSTANT_MILLIS)

private const val INSTANT_MILLIS = 700L

private class Request(val explained: Set<String>, val at: Long)

class Needs(
    val nearby: Need,
    val all: List<Need>,
    val missing: List<Need>,
    val denied: (Need) -> Boolean,
    val answer: (Need) -> Unit,
    private val context: Context,
) {
    val nearbyMissing get() = nearby in missing
    val wanted get() = missing.filter { it.wanted }

    fun pending(needs: List<Need>) = needs.filter { it in missing && (!it.onFirstUse || denied(it)) }

    fun label(need: Need) = if (need.permissions.isNotEmpty() && !denied(need)) context.getString(R.string.ui_allow) else need.label ?: context.getString(R.string.needs_open_settings)

    fun longLabel(need: Need) = if (label(need) == context.getString(R.string.ui_allow)) context.getString(R.string.needs_allow_what, need.title.lowercase()) else label(need)

    fun hint(list: List<Need>) = context.getString(R.string.needs_hint).takeIf { list.any(denied) }
}

@Composable
fun rememberNeeds(link: Link, resumeCount: Int, homes: List<FeatureHome>): Needs {
    val context = LocalContext.current
    val bluetooth by link.bluetooth.state.collectAsState()
    val pairedWithComputer by link.bluetooth.pairedWithComputer.collectAsState()
    var answered by remember { mutableIntStateOf(0) }
    var request by remember { mutableStateOf(Request(emptySet(), 0)) }
    val permissions = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { results ->
        results.forEach { (permission, granted) ->
            link.preferences.flag("denied.$permission", false).set(
                !granted && deniedForGood(permission in request.explained, (context as Activity).shouldShowRequestPermissionRationale(permission), SystemClock.elapsedRealtime() - request.at),
            )
        }
        answered++
        link.refresh()
    }
    val ask = { wanted: List<String> ->
        request = Request(wanted.filter((context as Activity)::shouldShowRequestPermissionRationale).toSet(), SystemClock.elapsedRealtime())
        permissions.launch(wanted.toTypedArray())
    }
    val denied = { need: Need -> need.permissions.any { link.preferences.flag("denied.$it", false).state.value } }
    val answer = { need: Need ->
        if (need.permissions.isEmpty() || denied(need)) context.startActivity(need.open(context)) else ask(need.permissions)
    }
    val nearbyTitle = stringResource(R.string.needs_nearby_title)
    val nearbyWhy = stringResource(R.string.needs_nearby_why)
    val notificationsTitle = stringResource(R.string.needs_notifications_title)
    val notificationsWhy = stringResource(R.string.needs_notifications_why)
    val batteryTitle = stringResource(R.string.needs_battery_title)
    val batteryWhy = stringResource(R.string.needs_battery_why)
    val allow = stringResource(R.string.ui_allow)
    val bluetoothTitle = stringResource(R.string.needs_bluetooth_title)
    val bluetoothWhy = stringResource(R.string.needs_bluetooth_why)
    val bluetoothSettings = stringResource(R.string.needs_bluetooth_settings)
    val nearby = remember(nearbyTitle, nearbyWhy) { Need(nearbyTitle, nearbyWhy, NEARBY_PERMISSIONS) }
    val all = remember(homes, bluetooth, pairedWithComputer, nearby, notificationsTitle, batteryTitle, bluetoothTitle) { listOfNotNull(
        nearby,
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) Need(notificationsTitle, notificationsWhy, listOf(Manifest.permission.POST_NOTIFICATIONS)) else null,
        Need(
            batteryTitle,
            batteryWhy,
            label = allow,
            granted = { it.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(it.packageName) },
            open = { Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:${it.packageName}".toUri()) },
        ),
        Need(
            bluetoothTitle,
            bluetoothWhy,
            optional = true,
            label = bluetoothSettings,
            granted = { bluetooth != BluetoothState.Off && (bluetooth != BluetoothState.Ready || pairedWithComputer) },
            open = { Intent(Settings.ACTION_BLUETOOTH_SETTINGS) },
        ),
    ) + homes.flatMap(FeatureHome::needs).distinct() }
    val missing = remember(resumeCount, answered, all) { all.filterNot { it.granted(context) } }
    val asking = missing.filter { it.wanted && it.permissions.isNotEmpty() && !denied(it) }
    LaunchedEffect(asking.map(Need::title)) {
        if (asking.isNotEmpty()) ask(asking.flatMap(Need::permissions))
    }
    return Needs(nearby, all, missing, denied, answer, context)
}
