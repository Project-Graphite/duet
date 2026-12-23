package com.projectgraphite.duet.feature.info

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.R
import android.app.ActivityManager
import android.app.WallpaperManager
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
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Item
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.link.DeviceInfo
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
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

class InfoFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val pc = MutableStateFlow<List<Pair<UiText, UiText>>>(emptyList())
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
        val details = if (status == null) rows else rows.filterNot { it.first == BATTERY_LABEL } + status.rows()
        FeatureHome(
            pages = if (link.state != LinkState.NotPaired) {
                listOf(Page(PC_PAGE, context.getString(R.string.info_pc), paired?.name.orEmpty(), DuetIcons.monitor, details.map { (label, value) -> Item(label.resolve(context), value.resolve(context)) }))
            } else {
                emptyList()
            },
        )
    }

    private companion object {
        const val REPORT_MILLIS = 60_000L
    }
}

const val PC_PAGE = "pc"

private val BATTERY_LABEL = UiText(R.string.info_battery)

private fun verbatim(text: String) = UiText(R.string.info_verbatim, listOf(text))

fun pcRows(body: JsonObject): List<Pair<UiText, UiText>> = listOfNotNull(
    body.text("name")?.let { UiText(R.string.info_name) to verbatim(it) },
    body.text("windows")?.let { UiText(R.string.info_windows) to verbatim(it) },
    (body["battery"] as? JsonObject)?.let { battery ->
        val level = battery.text("level")
        val charging = battery.text("charging") == "true"
        BATTERY_LABEL to when {
            level != null && charging -> UiText(R.string.info_battery_level_charging, listOf(level))
            level != null -> UiText(R.string.info_battery_level, listOf(level))
            charging -> UiText(R.string.info_charging)
            else -> verbatim("")
        }
    },
    body.text("uptimeSeconds")?.toLongOrNull()?.let { UiText(R.string.info_up_for) to uptime(it) },
    body.text("app")?.let { UiText(R.string.info_duet) to verbatim(it) },
)

private fun PcStatus.rows() = listOfNotNull(
    UiText(R.string.info_state) to UiText(if (locked) R.string.info_locked else R.string.info_unlocked),
    UiText(R.string.info_idle_time) to if (idleSeconds < 60) UiText(R.string.info_seconds, listOf(idleSeconds)) else uptime(idleSeconds),
    UiText(R.string.info_cpu) to UiText(R.string.info_percent, listOf(cpu)),
    memoryPercent()?.let { UiText(R.string.info_memory) to UiText(R.string.info_memory_value, listOf(gb(memoryUsed), gb(memoryTotal), it)) },
    (UiText(R.string.info_system_drive) to UiText(R.string.info_system_drive_value, listOf(gb(diskFree), gb(diskTotal)))).takeIf { diskTotal > 0 },
    battery?.let { BATTERY_LABEL to UiText(if (it.charging) R.string.info_battery_level_charging else R.string.info_battery_level, listOf(it.level)) },
    UiText(R.string.info_network) to UiText(
        when (network) {
            "ethernet" -> R.string.info_network_ethernet
            "wifi" -> R.string.route_wifi
            else -> R.string.info_network_none
        },
    ),
)
private fun PcStatus.memoryPercent() = if (memoryTotal > 0) (100.0 * memoryUsed / memoryTotal).roundToInt() else null

private fun gb(bytes: Long) = UiText(R.string.info_gb, listOf(bytes / BYTES_PER_GB))

private const val BYTES_PER_GB = 1_073_741_824.0

private fun JsonObject.text(key: String) = (this[key] as? JsonPrimitive)?.content?.take(MAX_VALUE)?.filter { !it.isISOControl() }?.ifEmpty { null }

private fun uptime(seconds: Long) = when {
    seconds >= 86_400 -> UiText(R.string.info_uptime_days, listOf(seconds / 86_400, seconds % 86_400 / 3_600))
    seconds >= 3_600 -> UiText(R.string.info_uptime_hours, listOf(seconds / 3_600, seconds % 3_600 / 60))
    else -> UiText(R.string.info_uptime_minutes, listOf(seconds / 60))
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
        wallpaper = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O_MR1) {
            WallpaperManager.getInstance(context).getWallpaperColors(WallpaperManager.FLAG_SYSTEM)?.let { colors ->
                listOfNotNull(colors.primaryColor, colors.secondaryColor, colors.tertiaryColor).map { "#%06X".format(it.toArgb() and 0xFFFFFF) }
            }
        } else {
            null
        },
    )
}
