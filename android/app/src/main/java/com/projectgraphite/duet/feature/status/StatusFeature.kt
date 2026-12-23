package com.projectgraphite.duet.feature.status

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.R
import android.app.NotificationManager
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.wifi.WifiManager
import android.os.BatteryManager
import android.os.Build
import android.provider.Settings
import android.telephony.PhoneStateListener
import android.telephony.SignalStrength
import android.telephony.TelephonyCallback
import android.telephony.TelephonyManager
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.post
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull

class StatusFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = context.getSystemService(NotificationManager::class.java)
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)
    private val telephony = context.getSystemService(TelephonyManager::class.java)
    private val status = MutableStateFlow(PhoneStatus(0, false, 0, 0, "none", false))
    private val policyAccess = MutableStateFlow(notifications.isNotificationPolicyAccessGranted)
    private val asked = MutableStateFlow(false)
    @Volatile private var signalListener: Any? = null

    override val module = Module("dnd", context.getString(R.string.status_dnd))

    override val settings = listOf(
        pick(
            DND, context.getString(R.string.status_mode), choice(OFF, context.getString(R.string.status_off)), choice(OFF, context.getString(R.string.status_off)),
            choice("priority", context.getString(R.string.status_priority)), choice("alarms", context.getString(R.string.status_alarms)), choice("silent", context.getString(R.string.status_silent)),
            owner = Owner.Phone,
        ),
    )

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            when (intent.action) {
                Intent.ACTION_BATTERY_CHANGED -> status.value = status.value.copy(
                    battery = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, 0) * 100 / intent.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1),
                    charging = intent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0,
                )
                BluetoothAdapter.ACTION_STATE_CHANGED -> status.value = status.value.copy(bluetooth = bluetoothOn())
                NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED -> publishDnd()
                NotificationManager.ACTION_NOTIFICATION_POLICY_ACCESS_GRANTED_CHANGED -> policyAccess.value = notifications.isNotificationPolicyAccessGranted
            }
        }
    }

    private val network = object : ConnectivityManager.NetworkCallback() {
        override fun onCapabilitiesChanged(network: Network, capabilities: NetworkCapabilities) {
            val wifi = capabilities.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
            status.value = status.value.copy(
                network = when {
                    wifi -> "wifi"
                    capabilities.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> "cellular"
                    else -> "none"
                },
                wifi = if (wifi) wifiLevel(capabilities.signalStrength) else 0,
            )
        }

        override fun onLost(network: Network) {
            status.value = status.value.copy(network = "none", wifi = 0)
        }
    }

    override fun start(scope: CoroutineScope) {
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_BATTERY_CHANGED)
            addAction(BluetoothAdapter.ACTION_STATE_CHANGED)
            addAction(NotificationManager.ACTION_INTERRUPTION_FILTER_CHANGED)
            addAction(NotificationManager.ACTION_NOTIFICATION_POLICY_ACCESS_GRANTED_CHANGED)
        }
        context.registerReceiver(receiver, filter)?.let { receiver.onReceive(context, it) }
        status.value = status.value.copy(bluetooth = bluetoothOn())
        connectivity.registerDefaultNetworkCallback(network)
        listenToSignal()
        publishDnd()
        scope.launch { status.collect { host.post(it) } }
        scope.launch {
            host.settings.values.map { it[DND]?.contentOrNull }.distinctUntilChanged().collectLatest { wanted ->
                val filter = FILTERS[wanted] ?: return@collectLatest
                if (notifications.currentInterruptionFilter == filter) return@collectLatest
                if (notifications.isNotificationPolicyAccessGranted) {
                    notifications.setInterruptionFilter(filter)
                    delay(SETTLE_MILLIS)
                } else {
                    asked.value = true
                }
                publishDnd()
            }
        }
    }

    override fun stop() {
        context.unregisterReceiver(receiver)
        connectivity.unregisterNetworkCallback(network)
        stopSignal()
    }

    override fun refresh() {
        policyAccess.value = notifications.isNotificationPolicyAccessGranted
    }

    override fun connected(route: RouteKind) {
        host.post(status.value)
    }

    override val home: Flow<FeatureHome> = combine(host.settings.values.map { it[DND]?.contentOrNull ?: OFF }.distinctUntilChanged(), policyAccess, asked) { dnd, allowed, wanted ->
        FeatureHome(
            card = FeatureCard(context.getString(R.string.status_dnd), dndLabel(dnd), if (dnd == OFF) Tone.Calm else Tone.Live),
            needs = listOf(
                Need(
                    context.getString(R.string.status_access_title),
                    context.getString(R.string.status_access_why),
                    granted = { it.getSystemService(NotificationManager::class.java).isNotificationPolicyAccessGranted },
                    open = { Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS) },
                    wanted = wanted && !allowed,
                ),
            ),
        )
    }

    private fun dndLabel(dnd: String) = settings.first().choices.firstOrNull { it.value.contentOrNull == dnd }?.label ?: context.getString(R.string.status_off)

    private fun publishDnd() = host.settings.change(DND, JsonPrimitive(currentDnd()))

    private fun currentDnd() = FILTERS.entries.firstOrNull { it.value == notifications.currentInterruptionFilter }?.key ?: OFF

    private fun bluetoothOn() = context.getSystemService(BluetoothManager::class.java)?.adapter?.isEnabled == true

    private fun wifiLevel(rssi: Int): Int {
        if (rssi == NetworkCapabilities.SIGNAL_STRENGTH_UNSPECIFIED) return 0
        val manager = context.getSystemService(WifiManager::class.java)
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            manager.calculateSignalLevel(rssi) * MAX_LEVEL / manager.maxSignalLevel.coerceAtLeast(1)
        } else {
            @Suppress("DEPRECATION")
            WifiManager.calculateSignalLevel(rssi, MAX_LEVEL + 1)
        }
    }

    private fun signal(strength: SignalStrength) {
        status.value = status.value.copy(signal = strength.level.coerceIn(0, MAX_LEVEL))
    }

    @Suppress("DEPRECATION")
    private fun listenToSignal() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            val callback = object : TelephonyCallback(), TelephonyCallback.SignalStrengthsListener {
                override fun onSignalStrengthsChanged(signalStrength: SignalStrength) = signal(signalStrength)
            }
            telephony.registerTelephonyCallback(context.mainExecutor, callback)
            signalListener = callback
        } else {
            val listener = object : PhoneStateListener() {
                @Deprecated("Replaced by TelephonyCallback on Android 12")
                override fun onSignalStrengthsChanged(signalStrength: SignalStrength) = signal(signalStrength)
            }
            telephony.listen(listener, PhoneStateListener.LISTEN_SIGNAL_STRENGTHS)
            signalListener = listener
        }
    }

    @Suppress("DEPRECATION")
    private fun stopSignal() {
        when (val listener = signalListener) {
            is TelephonyCallback -> if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) telephony.unregisterTelephonyCallback(listener)
            is PhoneStateListener -> telephony.listen(listener, PhoneStateListener.LISTEN_NONE)
        }
        signalListener = null
    }

    private companion object {
        const val DND = "phone.dnd"
        const val OFF = "off"
        const val MAX_LEVEL = 4
        const val SETTLE_MILLIS = 1_000L
        val FILTERS = mapOf(
            OFF to NotificationManager.INTERRUPTION_FILTER_ALL,
            "priority" to NotificationManager.INTERRUPTION_FILTER_PRIORITY,
            "alarms" to NotificationManager.INTERRUPTION_FILTER_ALARMS,
            "silent" to NotificationManager.INTERRUPTION_FILTER_NONE,
        )
    }
}
