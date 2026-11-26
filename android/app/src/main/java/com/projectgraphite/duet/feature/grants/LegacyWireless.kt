package com.projectgraphite.duet.feature.grants

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.provider.Settings
import android.util.Log
import com.projectgraphite.duet.core.BooleanPreference
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.OneTimeGrants
import com.projectgraphite.duet.core.link.DeviceInfo
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withTimeoutOrNull
import kotlin.coroutines.resume

class LegacyWireless(private val context: Context, private val switchedOn: BooleanPreference) {
    private val resolver = context.contentResolver
    private val nsd = context.getSystemService(NsdManager::class.java)
    @Volatile private var offLater: Job? = null

    suspend fun enable(scope: CoroutineScope): Int? {
        synchronized(this) {
            if (offLater?.isActive != true) {
                if (Settings.Global.getInt(resolver, ADB_WIFI_ENABLED, 0) != 1) {
                    switchedOn.commit(true)
                    Settings.Global.putInt(resolver, ADB_WIFI_ENABLED, 1)
                    Log.i(LOG_TAG, "Wireless debugging switched on for the one-time setup")
                }
                offLater = scope.launch {
                    delay(ON_MILLIS)
                    disable()
                }
            }
        }
        return withTimeoutOrNull(PORT_MILLIS) { tlsPort() }
    }

    @Synchronized
    fun disable() {
        offLater?.cancel()
        offLater = null
        if (!switchedOn.state.value) return
        if (OneTimeGrants.secureSettings(context)) Settings.Global.putInt(resolver, ADB_WIFI_ENABLED, 0)
        switchedOn.commit(false)
        Log.i(LOG_TAG, "Wireless debugging switched off after the one-time setup")
    }

    @Suppress("DEPRECATION")
    private suspend fun tlsPort(): Int? {
        val found = Channel<NsdServiceInfo>(Channel.UNLIMITED)
        var started = true
        val listener = object : NsdManager.DiscoveryListener {
            override fun onServiceFound(service: NsdServiceInfo) {
                found.trySend(service)
            }

            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                started = false
                found.close()
            }

            override fun onServiceLost(service: NsdServiceInfo) = Unit
            override fun onDiscoveryStarted(serviceType: String) = Unit
            override fun onDiscoveryStopped(serviceType: String) = Unit
            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) = Unit
        }
        nsd.discoverServices(ADB_TLS_SERVICE, NsdManager.PROTOCOL_DNS_SD, listener)
        try {
            val own = DeviceInfo.localIpv4Addresses()
            for (service in found) {
                resolve(service)?.takeIf { it.host?.hostAddress in own }?.let { return it.port }
            }
            return null
        } finally {
            if (started) nsd.stopServiceDiscovery(listener)
        }
    }

    @Suppress("DEPRECATION")
    private suspend fun resolve(service: NsdServiceInfo): NsdServiceInfo? = suspendCancellableCoroutine { continuation ->
        nsd.resolveService(service, object : NsdManager.ResolveListener {
            override fun onResolveFailed(service: NsdServiceInfo, errorCode: Int) = continuation.resume(null)

            override fun onServiceResolved(service: NsdServiceInfo) = continuation.resume(service)
        })
    }

    private companion object {
        const val ADB_WIFI_ENABLED = "adb_wifi_enabled"
        const val ADB_TLS_SERVICE = "_adb-tls-connect._tcp"
        const val PORT_MILLIS = 10_000L
        const val ON_MILLIS = 60_000L
    }
}
