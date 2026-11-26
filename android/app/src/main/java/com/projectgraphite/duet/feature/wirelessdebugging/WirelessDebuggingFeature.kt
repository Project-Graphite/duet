package com.projectgraphite.duet.feature.wirelessdebugging

import android.Manifest
import android.content.pm.PackageManager
import android.database.ContentObserver
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import androidx.compose.runtime.Composable
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeSlot
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.post
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

class WirelessDebuggingFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val resolver = context.contentResolver
    private val nsd = context.getSystemService(NsdManager::class.java)
    private val handler = Handler(Looper.getMainLooper())

    private val _state = MutableStateFlow(read(null, null))
    val state: StateFlow<AdbState> = _state.asStateFlow()

    val developerOptionsEnabled: Boolean
        get() = Settings.Global.getInt(resolver, Settings.Global.DEVELOPMENT_SETTINGS_ENABLED, 0) == 1

    private val observer = object : ContentObserver(handler) {
        override fun onChange(selfChange: Boolean) = refresh()
    }

    private val connectWatch = ServiceWatch("_adb-tls-connect._tcp") { port -> _state.update { read(port, it.pairingPort) } }
    private val pairingWatch = ServiceWatch("_adb-tls-pairing._tcp") { port -> _state.update { read(it.tlsPort, port) } }
    private var watchingServices = false

    override val messageTypes = setOf("enableWirelessDebugging")

    override fun start(scope: CoroutineScope) {
        resolver.registerContentObserver(Settings.Global.getUriFor(ADB_WIFI_ENABLED), false, observer)
        resolver.registerContentObserver(Settings.Global.getUriFor(Settings.Global.DEVELOPMENT_SETTINGS_ENABLED), false, observer)
        refresh()
        scope.launch { state.collect { host.post(it) } }
    }

    override fun stop() {
        resolver.unregisterContentObserver(observer)
        watchServices(false)
    }

    override fun connected(overBluetooth: Boolean) {
        watchServices(!overBluetooth)
        host.post(state.value)
    }

    override fun disconnected() = watchServices(false)

    override fun receive(type: String, body: JsonObject) {
        enable()
        host.post(state.value)
    }

    override fun homeRows(slot: HomeSlot, connected: Boolean, resumeCount: Int): List<@Composable () -> Unit> =
        if (slot == HomeSlot.Connections) listOf { WirelessDebuggingRow(this, resumeCount) } else emptyList()

    @Synchronized
    private fun watchServices(enabled: Boolean) {
        watchingServices = enabled
        if (enabled) return refresh()
        connectWatch.stop()
        pairingWatch.stop()
        _state.update { read(null, null) }
    }

    @Synchronized
    override fun refresh() {
        if (watchingServices) {
            connectWatch.start()
            pairingWatch.start()
        }
        _state.update { read(it.tlsPort, it.pairingPort) }
    }

    private fun enable() {
        if (!canEnable()) return
        Settings.Global.putInt(resolver, ADB_WIFI_ENABLED, 1)
        refresh()
    }

    private fun canEnable() = context.checkSelfPermission(Manifest.permission.WRITE_SECURE_SETTINGS) == PackageManager.PERMISSION_GRANTED

    private fun read(tlsPort: Int?, pairingPort: Int?) = AdbState(
        wirelessDebugging = Settings.Global.getInt(resolver, ADB_WIFI_ENABLED, 0) == 1,
        canEnable = canEnable(),
        tlsPort = tlsPort,
        pairingPort = pairingPort,
        developerOptions = developerOptionsEnabled,
    )

    private inner class ServiceWatch(private val type: String, private val onPort: (Int?) -> Unit) {
        private val pending = ArrayDeque<NsdServiceInfo>()
        private var resolving = false
        private var ownService: String? = null
        @Volatile private var listener: NsdManager.DiscoveryListener? = null

        fun start() {
            if (listener != null) return
            val next = object : NsdManager.DiscoveryListener {
                override fun onServiceFound(service: NsdServiceInfo) {
                    handler.post {
                        pending.addLast(service)
                        resolveNext()
                    }
                }

                override fun onServiceLost(service: NsdServiceInfo) {
                    handler.post {
                        if (service.serviceName == ownService) {
                            ownService = null
                            report(null)
                        }
                    }
                }

                override fun onDiscoveryStarted(serviceType: String) = Unit
                override fun onDiscoveryStopped(serviceType: String) = Unit
                override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {
                    if (listener === this) listener = null
                }
                override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) = Unit
            }
            listener = next
            nsd.discoverServices(type, NsdManager.PROTOCOL_DNS_SD, next)
        }

        fun stop() {
            val current = listener ?: return
            listener = null
            nsd.stopServiceDiscovery(current)
        }

        private fun report(port: Int?) {
            if (listener != null) onPort(port)
        }

        @Suppress("DEPRECATION")
        private fun resolveNext() {
            if (resolving) return
            val next = pending.removeFirstOrNull() ?: return
            resolving = true
            nsd.resolveService(next, object : NsdManager.ResolveListener {
                override fun onResolveFailed(service: NsdServiceInfo, errorCode: Int) {
                    handler.post {
                        resolving = false
                        resolveNext()
                    }
                }

                override fun onServiceResolved(service: NsdServiceInfo) {
                    handler.post {
                        resolving = false
                        if (service.host?.hostAddress in DeviceInfo.localIpv4Addresses()) {
                            ownService = service.serviceName
                            report(service.port)
                        }
                        resolveNext()
                    }
                }
            })
        }
    }

    private companion object {
        const val ADB_WIFI_ENABLED = "adb_wifi_enabled"
    }
}
