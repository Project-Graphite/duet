package com.projectgraphite.duet.feature.battery

import com.projectgraphite.duet.core.RouteKind
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.post
import kotlinx.coroutines.CoroutineScope

class BatteryFeature(private val host: FeatureHost) : Feature {
    private var battery = Battery(0, false)

    private val batteryReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, 0) * 100 / intent.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1)
            val charging = intent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0
            val next = Battery(level, charging)
            if (next == battery) return
            battery = next
            host.post(next)
        }
    }

    override fun start(scope: CoroutineScope) {
        host.context.registerReceiver(batteryReceiver, IntentFilter(Intent.ACTION_BATTERY_CHANGED))?.let { batteryReceiver.onReceive(host.context, it) }
    }

    override fun stop() = host.context.unregisterReceiver(batteryReceiver)

    override fun connected(route: RouteKind) {
        host.post(battery)
    }
}
