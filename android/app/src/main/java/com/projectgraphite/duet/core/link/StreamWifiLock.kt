package com.projectgraphite.duet.core.link

import android.content.Context
import android.net.wifi.WifiManager
import android.os.Build

class StreamWifiLock(context: Context) {
    private val wifi = context.applicationContext.getSystemService(WifiManager::class.java)
    private val holders = mutableSetOf<Any>()

    @Suppress("DEPRECATION")
    private val locks = buildList {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.UPSIDE_DOWN_CAKE) add(wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "duet:stream"))
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) add(wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "duet:stream-low-latency"))
    }.onEach { it.setReferenceCounted(false) }

    @Synchronized
    fun hold(holder: Any, held: Boolean) {
        if (held) holders += holder else holders -= holder
        locks.forEach { if (holders.isNotEmpty()) it.acquire() else if (it.isHeld) it.release() }
    }
}
