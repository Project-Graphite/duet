package com.projectgraphite.duet.feature.info

import com.projectgraphite.duet.core.RouteKind
import android.app.ActivityManager
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.hardware.display.DisplayManager
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.wifi.WifiInfo
import android.os.BatteryManager
import android.os.Build
import android.os.Environment
import android.os.StatFs
import android.os.SystemClock
import android.view.Display
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import java.util.Locale
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlin.math.roundToInt
import kotlin.math.roundToLong

class InfoFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val pc = MutableStateFlow<List<Pair<String, String>>>(emptyList())
    private val status = MutableStateFlow<PcStatus?>(null)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var reporting: Job? = null

    override val messageTypes = setOf("pcInfo", "pcStatus")

    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun connected(route: RouteKind) {
        reporting?.cancel()
        reporting = scope?.launch {
            while (isActive) {
                host.post(phoneInfo(context))
                delay(REPORT_MILLIS)
            }
        }
    }

    override fun disconnected() {
        reporting?.cancel()
        pc.value = emptyList()
        status.value = null
    }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "pcInfo" -> pc.value = pcRows(body)
            "pcStatus" -> status.value = body.decode<PcStatus>()
        }
    }

    override val home: Flow<FeatureHome> = combine(host.status, host.connectedPc, pc, status) { link, paired, rows, status ->
        val details = if (status == null) rows else rows.filterNot { it.first == "Battery" } + status.rows()
        val summary = status?.homeLines() ?: if (rows.isEmpty()) emptyList() else listOf("Status unavailable")
        FeatureHome(
            widgets = if (link.state == LinkState.Connected && paired != null) listOf(DashWidget("pc", "PC", true) { PcWidget(summary, it) }) else emptyList(),
            pages = if (link.state != LinkState.NotPaired) {
                listOf(Page("pc", "PC", paired?.name.orEmpty(), DuetIcons.monitor, details.map { (label, value) -> Item(label, value) }))
            } else {
                emptyList()
            },
        )
    }

    private companion object {
        const val REPORT_MILLIS = 60_000L
    }
}

fun pcRows(body: JsonObject): List<Pair<String, String>> = listOfNotNull(
    body.text("name")?.let { "Name" to it },
    body.text("windows")?.let { "Windows" to it },
    (body["battery"] as? JsonObject)?.let { battery ->
        "Battery" to listOfNotNull(battery.text("level")?.let { "$it%" }, "charging".takeIf { battery.text("charging") == "true" }).joinToString(", ")
    },
    body.text("uptimeSeconds")?.toLongOrNull()?.let { "Up for" to uptime(it) },
    body.text("app")?.let { "Duet" to it },
)

internal fun PcStatus.homeLines() = listOf(
    "${desktopState()} · " + when {
        idleSeconds < 60 -> "active now"
        idleSeconds < 3600 -> "idle ${idleSeconds / 60} min"
        idleSeconds < 86400 -> "idle ${idleSeconds / 3600} h"
        else -> "idle ${idleSeconds / 86400} d"
    },
    listOfNotNull(
        battery?.let { "Battery ${it.level}%" },
        "CPU $cpu%",
        memoryPercent()?.let { "Memory $it%" },
        "${(diskFree / BYTES_PER_GB).roundToLong()} GB free".takeIf { diskTotal > 0 },
    ).joinToString(" · "),
)

private fun PcStatus.rows() = listOfNotNull(
    "State" to desktopState(),
    "Idle time" to if (idleSeconds < 60) "$idleSeconds sec" else uptime(idleSeconds),
    "CPU" to "$cpu%",
    memoryPercent()?.let { "Memory" to "${gb(memoryUsed)} of ${gb(memoryTotal)} ($it%)" },
    ("System drive" to "${gb(diskFree)} free of ${gb(diskTotal)}").takeIf { diskTotal > 0 },
    battery?.let { "Battery" to ("${it.level}%" + if (it.charging) ", charging" else "") },
    "Network" to when (network) {
        "ethernet" -> "Ethernet"
        "wifi" -> "Wi-Fi"
        else -> "None"
    },
)

private fun PcStatus.desktopState() = if (locked) "Locked" else "Unlocked"

private fun PcStatus.memoryPercent() = if (memoryTotal > 0) (100.0 * memoryUsed / memoryTotal).roundToInt() else null

private fun gb(bytes: Long) = String.format(Locale.getDefault(), "%.1f GB", bytes / BYTES_PER_GB)

private const val BYTES_PER_GB = 1_073_741_824.0

private fun JsonObject.text(key: String) = (this[key] as? JsonPrimitive)?.content?.take(MAX_VALUE)?.filter { !it.isISOControl() }?.ifEmpty { null }

private fun uptime(seconds: Long) = when {
    seconds >= 86_400 -> "${seconds / 86_400} d ${seconds % 86_400 / 3_600} h"
    seconds >= 3_600 -> "${seconds / 3_600} h ${seconds % 3_600 / 60} min"
    else -> "${seconds / 60} min"
}

private const val MAX_VALUE = 120
private fun phoneInfo(context: Context): PhoneInfo {
    val battery = context.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
    val storage = StatFs(Environment.getDataDirectory().path)
    val memory = ActivityManager.MemoryInfo().also { context.getSystemService(ActivityManager::class.java).getMemoryInfo(it) }
    val display = context.getSystemService(DisplayManager::class.java).getDisplay(Display.DEFAULT_DISPLAY)
    val connectivity = context.getSystemService(ConnectivityManager::class.java)
    val capabilities = connectivity.getNetworkCapabilities(connectivity.activeNetwork)
    return PhoneInfo(
        android = Build.VERSION.RELEASE,
        securityPatch = Build.VERSION.SECURITY_PATCH,
        model = "${Build.MANUFACTURER} ${Build.MODEL}",
        battery = battery?.let {
            PhoneBattery(
                level = it.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) * 100 / it.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1),
                charging = it.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0,
                temperature = it.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) / 10.0,
                health = when (it.getIntExtra(BatteryManager.EXTRA_HEALTH, 0)) {
                    BatteryManager.BATTERY_HEALTH_GOOD -> "good"
                    BatteryManager.BATTERY_HEALTH_OVERHEAT -> "overheat"
                    BatteryManager.BATTERY_HEALTH_COLD -> "cold"
                    BatteryManager.BATTERY_HEALTH_DEAD -> "dead"
                    BatteryManager.BATTERY_HEALTH_OVER_VOLTAGE -> "over-voltage"
                    else -> "unknown"
                },
            )
        },
        storage = Space(storage.availableBytes, storage.totalBytes),
        memory = Space(memory.availMem, memory.totalMem),
        display = PhoneDisplay(display.mode.physicalWidth, display.mode.physicalHeight, display.supportedModes.maxOf { it.refreshRate }.roundToInt()),
        network = PhoneNetwork(
            type = when {
                capabilities == null -> "none"
                capabilities.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> "wifi"
                capabilities.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> "ethernet"
                capabilities.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) -> "cellular"
                else -> "other"
            },
            address = DeviceInfo.localIpv4Addresses().firstOrNull(),
            linkMbps = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) (capabilities?.transportInfo as? WifiInfo)?.linkSpeed?.takeIf { it > 0 } else null,
        ),
        uptimeSeconds = SystemClock.elapsedRealtime() / 1000,
        app = BuildConfig.VERSION_NAME,
    )
}
