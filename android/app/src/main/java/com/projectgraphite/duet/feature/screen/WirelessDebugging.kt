package com.projectgraphite.duet.feature.screen

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.provider.Settings
import androidx.annotation.StringRes
import androidx.core.content.edit
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.OneTimeGrants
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
) {
    companion object {
        const val UNTOUCHED = -1
    }
}

interface WirelessSnapshotStore {
    fun load(): WirelessSnapshot?

    fun save(snapshot: WirelessSnapshot): Boolean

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

@StringRes
fun scrcpyUnavailableReason(onWifi: Boolean, hasExtras: Boolean): Int? = when {
    !onWifi && !hasExtras -> R.string.screen_scrcpy_needs_both
    !hasExtras -> R.string.screen_scrcpy_needs_extras
    !onWifi -> R.string.screen_scrcpy_needs_wifi
    else -> null
}

class WirelessDebuggingController(
    private val settings: GlobalSettings,
    private val store: WirelessSnapshotStore,
    private val hasGrant: () -> Boolean,
    private val supported: () -> Boolean,
    private val findPort: suspend () -> AdbPortLookup,
    private val graceMillis: Long = GRACE_MILLIS,
    private val lateApprovalMillis: Long = LATE_APPROVAL_MILLIS,
    private val lateApprovalPollMillis: Long = LATE_APPROVAL_POLL_MILLIS,
) {
    private val lock = Any()
    private var generation = 0
    private var epoch = 0
    private var live = false
    private var graceJob: Job? = null
    private var lateApprovalJob: Job? = null
    private var ownerPcId: String? = null
    private var attempts = 0
    private val holders = mutableMapOf<String, Int>()

    val currentEpoch: Int get() = synchronized(lock) { epoch }

    fun isCurrent(sessionEpoch: Int): Boolean = synchronized(lock) { live && sessionEpoch == epoch }

    fun restoreIfNeeded() {
        synchronized(lock) {
            generation++
            graceJob?.cancel()
            graceJob = null
            lateApprovalJob?.cancel()
            lateApprovalJob = null
            ownerPcId = null
            holders.clear()
            restoreLocked()
        }
    }

    fun restoreWifiLeftOnBeforeSnapshots() {
        synchronized(lock) {
            if (store.load() == null) store.save(WirelessSnapshot(1, 1, 0))
        }
        restoreIfNeeded()
    }

    suspend fun enable(holder: String, pcId: String, sessionEpoch: Int, onWifi: Boolean, scope: CoroutineScope, wifiFlagOnly: Boolean = false): WirelessResult {
        if (!hasGrant()) return WirelessResult.Failed("needs-extras")
        if (!onWifi) return WirelessResult.Failed("needs-wifi")
        if (!supported()) return WirelessResult.Failed("unavailable")
        val attempt = synchronized(lock) {
            if (!live || sessionEpoch != epoch) return WirelessResult.Failed("unavailable")
            graceJob?.cancel()
            graceJob = null
            lateApprovalJob?.cancel()
            lateApprovalJob = null
            val keys = if (wifiFlagOnly) listOf(ADB_WIFI_ENABLED) else listOf(DEVELOPMENT_SETTINGS_ENABLED, ADB_ENABLED, ADB_WIFI_ENABLED)
            val stored = store.load()
            val recorded = (stored ?: WirelessSnapshot(WirelessSnapshot.UNTOUCHED, WirelessSnapshot.UNTOUCHED, WirelessSnapshot.UNTOUCHED)).let { snapshot ->
                WirelessSnapshot(
                    recordedValue(snapshot.developmentSettingsEnabled, DEVELOPMENT_SETTINGS_ENABLED, keys),
                    recordedValue(snapshot.adbEnabled, ADB_ENABLED, keys),
                    recordedValue(snapshot.adbWifiEnabled, ADB_WIFI_ENABLED, keys),
                )
            }
            if (recorded != stored && !store.save(recorded)) return WirelessResult.Failed("unavailable")
            val mine = ++attempts
            holders[holder] = mine
            ownerPcId = pcId
            if (!keys.all(::ensureOn)) {
                releaseLocked(holder)
                return WirelessResult.Failed("unavailable")
            }
            ++generation
            mine
        }
        val lookup = try {
            findPort()
        } catch (cancelled: CancellationException) {
            synchronized(lock) {
                if (holders[holder] == attempt) releaseLocked(holder)
            }
            throw cancelled
        }
        return synchronized(lock) {
            val owned = holders[holder] == attempt
            if (!owned || !live || sessionEpoch != epoch) {
                if (owned) releaseLocked(holder)
                WirelessResult.Failed("unavailable")
            } else when (lookup) {
                is AdbPortLookup.Found -> WirelessResult.Ready(lookup.port)
                AdbPortLookup.NotFound -> {
                    holders -= holder
                    if (holders.isEmpty()) {
                        ownerPcId = null
                        restoreLocked(retain = true)
                        watchLateApprovalLocked(scope)
                    }
                    WirelessResult.Failed("network-not-allowed")
                }
                AdbPortLookup.Unavailable -> {
                    releaseLocked(holder)
                    WirelessResult.Failed("unavailable")
                }
            }
        }
    }

    fun release(holder: String) {
        synchronized(lock) {
            if (holder !in holders) return
            releaseLocked(holder)
        }
    }

    fun sessionEnded(scope: CoroutineScope) {
        synchronized(lock) {
            live = false
            if (store.load() == null) return
            if (holders.isEmpty()) restoreLocked(retain = lateApprovalJob != null) else startGraceLocked(scope)
        }
    }

    fun sessionConnected(pcId: String?, route: RouteKind, scope: CoroutineScope) {
        synchronized(lock) {
            epoch++
            live = true
            if (store.load() == null) return
            if (holders.isEmpty()) {
                restoreLocked(retain = lateApprovalJob != null)
            } else if (route != RouteKind.WiFi || (ownerPcId != null && pcId != ownerPcId)) {
                generation++
                graceJob?.cancel()
                graceJob = null
                lateApprovalJob?.cancel()
                lateApprovalJob = null
                ownerPcId = null
                holders.clear()
                restoreLocked()
            } else if (graceJob == null) {
                startGraceLocked(scope)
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
                holders.clear()
                restoreLocked()
            }
        }
    }

    private fun startGraceLocked(scope: CoroutineScope) {
        val mine = ++generation
        graceJob?.cancel()
        graceJob = scope.launch {
            delay(graceMillis)
            synchronized(lock) {
                if (generation != mine) return@synchronized
                graceJob = null
                ownerPcId = null
                holders.clear()
                restoreLocked()
            }
        }
    }

    fun approveNetwork(scope: CoroutineScope) {
        synchronized(lock) {
            if (lateApprovalJob == null) return
            generation++
            val mine = generation
            lateApprovalJob?.cancel()
            lateApprovalJob = scope.launch {
                withTimeoutOrNull(lateApprovalMillis) {
                    var found = false
                    while (!found && synchronized(lock) { generation == mine && holders.isEmpty() }) {
                        found = findPort() is AdbPortLookup.Found
                        if (!found) delay(lateApprovalPollMillis)
                    }
                }
                endLateApproval(mine)
            }
        }
    }

    private fun watchLateApprovalLocked(scope: CoroutineScope) {
        val mine = generation
        lateApprovalJob?.cancel()
        lateApprovalJob = scope.launch {
            var waited = 0L
            while (waited < lateApprovalMillis) {
                delay(lateApprovalPollMillis)
                waited += lateApprovalPollMillis
                val stop = synchronized(lock) {
                    generation != mine || holders.isNotEmpty() || run { restoreLocked(retain = true); false }
                }
                if (stop) return@launch
            }
            endLateApproval(mine)
        }
    }

    private fun endLateApproval(mine: Int) {
        synchronized(lock) {
            if (generation != mine) return@synchronized
            lateApprovalJob = null
            if (holders.isEmpty()) restoreLocked()
        }
    }

    private fun releaseLocked(holder: String) {
        holders -= holder
        if (holders.isEmpty()) {
            generation++
            graceJob?.cancel()
            graceJob = null
            lateApprovalJob?.cancel()
            lateApprovalJob = null
            ownerPcId = null
            restoreLocked()
        }
    }

    private fun recordedValue(recorded: Int, key: String, keys: List<String>) =
        if (recorded == WirelessSnapshot.UNTOUCHED && key in keys) settings.getInt(key, 0) else recorded

    private fun ensureOn(key: String): Boolean =
        settings.getInt(key, 0) != 0 || settings.putInt(key, 1)

    private fun restoreLocked(retain: Boolean = false): Boolean {
        val snapshot = store.load() ?: return true
        if (!hasGrant()) return false
        restoreSetting(ADB_WIFI_ENABLED, snapshot.adbWifiEnabled)
        restoreSetting(ADB_ENABLED, snapshot.adbEnabled)
        restoreSetting(DEVELOPMENT_SETTINGS_ENABLED, snapshot.developmentSettingsEnabled)
        val settled = settled(ADB_WIFI_ENABLED, snapshot.adbWifiEnabled) &&
            settled(ADB_ENABLED, snapshot.adbEnabled) &&
            settled(DEVELOPMENT_SETTINGS_ENABLED, snapshot.developmentSettingsEnabled)
        if (settled && !retain) store.clear()
        return settled
    }

    private fun restoreSetting(key: String, original: Int) {
        if (original == 0 && settings.getInt(key, 0) != 0) settings.putInt(key, 0)
    }

    private fun settled(key: String, original: Int) = original != 0 || settings.getInt(key, 0) == 0

    companion object {
        const val DEVELOPMENT_SETTINGS_ENABLED = "development_settings_enabled"
        const val ADB_ENABLED = "adb_enabled"
        const val ADB_WIFI_ENABLED = "adb_wifi_enabled"
        const val GRACE_MILLIS = 60_000L
        const val LATE_APPROVAL_MILLIS = 600_000L
        const val LATE_APPROVAL_POLL_MILLIS = 3_000L
    }
}

object WirelessSettingsOwner {
    @Volatile private var instance: WirelessDebuggingController? = null

    fun of(context: Context): WirelessDebuggingController = instance ?: synchronized(this) {
        instance ?: context.applicationContext.let { app ->
            WirelessDebuggingController(
                AndroidGlobalSettings(app),
                PrefsWirelessSnapshotStore(app),
                { OneTimeGrants.secureSettings(app) },
                { android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.R },
                { findAdbTlsPort(app) },
            )
        }.also { instance = it }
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

    override fun save(snapshot: WirelessSnapshot): Boolean = prefs.edit()
        .putBoolean(KEY_ACTIVE, true)
        .putInt(KEY_DEV, snapshot.developmentSettingsEnabled)
        .putInt(KEY_ADB, snapshot.adbEnabled)
        .putInt(KEY_ADB_WIFI, snapshot.adbWifiEnabled)
        .commit()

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
