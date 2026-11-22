package com.projectgraphite.duet.link

import android.content.Context
import android.net.wifi.WifiManager
import android.os.Build

class StreamWifiLock(context: Context) {
    private val wifi = context.applicationContext.getSystemService(WifiManager::class.java)

    @Suppress("DEPRECATION")
    private val locks = buildList {
        add(wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "duet:stream"))
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) add(wifi.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "duet:stream-low-latency"))
    }.onEach { it.setReferenceCounted(false) }

    fun hold(streaming: Boolean) = locks.forEach { if (streaming) it.acquire() else if (it.isHeld) it.release() }
}
