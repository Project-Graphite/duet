package com.projectgraphite.duet.feature.screen

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.provider.Settings
import androidx.core.content.edit
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.link.DeviceInfo
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withTimeoutOrNull
import kotlin.coroutines.resume

interface GlobalSettings {
    fun getInt(name: String, default: Int): Int

    fun putInt(name: String, value: Int): Boolean
}

data class WirelessSnapshot(
    val developmentSettingsEnabled: Int,
    val adbEnabled: Int,
    val adbWifiEnabled: Int,
)

interface WirelessSnapshotStore {
    fun load(): WirelessSnapshot?

    fun save(snapshot: WirelessSnapshot)

    fun clear()
}

sealed class AdbPortLookup {
    data class Found(val port: Int) : AdbPortLookup()

    data object NotFound : AdbPortLookup()

    data object Unavailable : AdbPortLookup()
}

sealed class WirelessResult {
    data class Ready(val port: Int) : WirelessResult()

    data class Failed(val error: String) : WirelessResult()
}

fun scrcpyUnavailableReason(onWifi: Boolean, hasExtras: Boolean): String? = when {
    !onWifi && !hasExtras -> "Needs Hands-free extras and Wi-Fi."
    !hasExtras -> "Needs Hands-free extras."
    !onWifi -> "Needs Wi-Fi."
    else -> null
}

class WirelessDebuggingController(
    private val settings: GlobalSettings,
    private val store: WirelessSnapshotStore,
    private val hasGrant: () -> Boolean,
    private val supported: () -> Boolean,
    private val findPort: suspend () -> AdbPortLookup,
    private val graceMillis: Long = GRACE_MILLIS,
) {
    private val lock = Any()
    private var generation = 0
    private var graceJob: Job? = null
    private var ownerPcId: String? = null

    fun restoreIfNeeded() {
        synchronized(lock) {
            generation++
            graceJob?.cancel()
            graceJob = null
            ownerPcId = null
            restoreLocked()
        }
    }

    suspend fun enable(pcId: String, onWifi: Boolean): WirelessResult {
        if (!hasGrant()) return WirelessResult.Failed("needs-extras")
        if (!onWifi) return WirelessResult.Failed("needs-wifi")
        if (!supported()) return WirelessResult.Failed("unavailable")
        val attempt = synchronized(lock) {
            graceJob?.cancel()
            graceJob = null
            ownerPcId = pcId
            if (store.load() == null) {
                store.save(
                    WirelessSnapshot(
                        settings.getInt(DEVELOPMENT_SETTINGS_ENABLED, 0),
                        settings.getInt(ADB_ENABLED, 0),
                        settings.getInt(ADB_WIFI_ENABLED, 0),
                    ),
                )
            }
            if (!turnOnLocked()) {
                restoreLocked()
                ownerPcId = null
                return WirelessResult.Failed("unavailable")
            }
            ++generation
        }
        val lookup = try {
            findPort()
        } catch (cancelled: CancellationException) {
            synchronized(lock) {
                if (generation == attempt) {
                    restoreLocked()
                    ownerPcId = null
                }
            }
            throw cancelled
        }
        return synchronized(lock) {
            if (generation != attempt) {
                WirelessResult.Failed("unavailable")
            } else when (lookup) {
                is AdbPortLookup.Found -> WirelessResult.Ready(lookup.port)
                AdbPortLookup.NotFound -> {
                    restoreLocked()
                    ownerPcId = null
                    WirelessResult.Failed("network-not-allowed")
                }
                AdbPortLookup.Unavailable -> {
                    restoreLocked()
                    ownerPcId = null
                    WirelessResult.Failed("unavailable")
                }
            }
        }
    }

    fun disable() = restoreIfNeeded()

    fun sessionEnded(scope: CoroutineScope) {
        synchronized(lock) {
            if (store.load() == null) return
            startGraceLocked(scope)
        }
    }

    fun sessionConnected(pcId: String?, route: RouteKind, scope: CoroutineScope) {
        synchronized(lock) {
            if (store.load() == null) return
            if (route != RouteKind.WiFi || (ownerPcId != null && pcId != ownerPcId)) {
                generation++
                graceJob?.cancel()
                graceJob = null
                ownerPcId = null
                restoreLocked()
            } else if (graceJob == null) {
                startGraceLocked(scope)
            }
        }
    }

    private fun startGraceLocked(scope: CoroutineScope) {
        generation++
        graceJob?.cancel()
        graceJob = scope.launch {
            delay(graceMillis)
            synchronized(lock) {
                graceJob = null
                ownerPcId = null
                restoreLocked()
            }
        }
    }

    fun onScreenIdle() {
        synchronized(lock) {
            if (graceJob != null) {
                generation++
                graceJob?.cancel()
                graceJob = null
                ownerPcId = null
                restoreLocked()
            }
        }
    }

    private fun turnOnLocked(): Boolean =
        ensureOn(DEVELOPMENT_SETTINGS_ENABLED) && ensureOn(ADB_ENABLED) && ensureOn(ADB_WIFI_ENABLED)

    private fun ensureOn(key: String): Boolean =
        settings.getInt(key, 0) != 0 || settings.putInt(key, 1)

    private fun restoreLocked() {
        val snapshot = store.load() ?: return
        if (hasGrant()) {
            restoreSetting(ADB_WIFI_ENABLED, snapshot.adbWifiEnabled)
            restoreSetting(ADB_ENABLED, snapshot.adbEnabled)
            restoreSetting(DEVELOPMENT_SETTINGS_ENABLED, snapshot.developmentSettingsEnabled)
        }
        store.clear()
    }

    private fun restoreSetting(key: String, original: Int) {
        if (settings.getInt(key, 0) != original) settings.putInt(key, original)
    }

    companion object {
        const val DEVELOPMENT_SETTINGS_ENABLED = "development_settings_enabled"
        const val ADB_ENABLED = "adb_enabled"
        const val ADB_WIFI_ENABLED = "adb_wifi_enabled"
        const val GRACE_MILLIS = 60_000L
    }
}

class AndroidGlobalSettings(context: Context) : GlobalSettings {
    private val resolver = context.contentResolver

    override fun getInt(name: String, default: Int): Int = Settings.Global.getInt(resolver, name, default)

    override fun putInt(name: String, value: Int): Boolean = try {
        Settings.Global.putInt(resolver, name, value)
    } catch (_: SecurityException) {
        false
    }
}

class PrefsWirelessSnapshotStore(context: Context) : WirelessSnapshotStore {
    private val prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    override fun load(): WirelessSnapshot? {
        if (!prefs.getBoolean(KEY_ACTIVE, false)) return null
        return WirelessSnapshot(
            prefs.getInt(KEY_DEV, 0),
            prefs.getInt(KEY_ADB, 0),
            prefs.getInt(KEY_ADB_WIFI, 0),
        )
    }

    override fun save(snapshot: WirelessSnapshot) {
        prefs.edit(commit = true) {
            putBoolean(KEY_ACTIVE, true)
            putInt(KEY_DEV, snapshot.developmentSettingsEnabled)
            putInt(KEY_ADB, snapshot.adbEnabled)
            putInt(KEY_ADB_WIFI, snapshot.adbWifiEnabled)
        }
    }

    override fun clear() {
        prefs.edit(commit = true) { clear() }
    }

    private companion object {
        const val PREFS_NAME = "wireless_debugging"
        const val KEY_ACTIVE = "active"
        const val KEY_DEV = "dev"
        const val KEY_ADB = "adb"
        const val KEY_ADB_WIFI = "adb_wifi"
    }
}

@Suppress("DEPRECATION")
internal suspend fun findAdbTlsPort(context: Context): AdbPortLookup {
    val nsd = context.getSystemService(NsdManager::class.java) ?: return AdbPortLookup.Unavailable
    return withTimeoutOrNull(PORT_MILLIS) {
        val found = Channel<NsdServiceInfo>(Channel.UNLIMITED)
        var started = true
        var failedToStart = false
        val listener = object : NsdManager.DiscoveryListener {
            override fun onServiceFound(service: NsdServiceInfo) {
                found.trySend(service)
            }

            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                started = false
                failedToStart = true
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
                resolveAdbService(nsd, service)?.takeIf { it.host?.hostAddress in own && it.port in 1..65535 }?.let { return@withTimeoutOrNull AdbPortLookup.Found(it.port) }
            }
            if (failedToStart) AdbPortLookup.Unavailable else AdbPortLookup.NotFound
        } finally {
            if (started) runCatching { nsd.stopServiceDiscovery(listener) }
        }
    } ?: AdbPortLookup.NotFound
}

@Suppress("DEPRECATION")
private suspend fun resolveAdbService(nsd: NsdManager, service: NsdServiceInfo): NsdServiceInfo? = suspendCancellableCoroutine { continuation ->
    nsd.resolveService(service, object : NsdManager.ResolveListener {
        override fun onResolveFailed(service: NsdServiceInfo, errorCode: Int) {
            if (continuation.isActive) continuation.resume(null)
        }

        override fun onServiceResolved(service: NsdServiceInfo) {
            if (continuation.isActive) continuation.resume(service)
        }
    })
}

private const val ADB_TLS_SERVICE = "_adb-tls-connect._tcp"
private const val PORT_MILLIS = 10_000L
