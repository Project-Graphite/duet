package com.projectgraphite.duet.feature.wirelessdebugging

import android.content.Intent
import android.os.Build
import android.provider.Settings
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.ui.ChecklistRow

@Composable
fun WirelessDebuggingRow(wirelessDebugging: WirelessDebuggingFeature, resumeCount: Int) {
    val context = LocalContext.current
    val adb by wirelessDebugging.state.collectAsState()
    val developerOptions = remember(resumeCount, adb) { wirelessDebugging.developerOptionsEnabled }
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
}
