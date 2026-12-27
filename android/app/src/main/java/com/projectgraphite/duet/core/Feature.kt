package com.projectgraphite.duet.core

import android.app.Activity
import android.app.PendingIntent
import android.content.ClipData
import android.content.Context
import android.content.Intent
import androidx.annotation.StringRes
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.capture.ScreenCapture
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.flowOf
import kotlinx.serialization.json.JsonObject
import java.io.InputStream
import java.io.OutputStream
import javax.net.ssl.SSLSocket

const val LOG_TAG = "Duet"

enum class RouteKind(@StringRes val label: Int) { WiFi(R.string.route_wifi), Bluetooth(R.string.route_bluetooth), Away(R.string.route_away) }

interface FeatureHost {
    val context: Context
    val preferences: AppPreferences
    val pairedPcs: StateFlow<List<PairedPc>>
    val connectedPc: StateFlow<PairedPc?>
    val connectedPcApp: StateFlow<String?>
    val connectedRoute: StateFlow<RouteKind?>
    val savingData: Boolean
    val status: StateFlow<LinkStatus>
    val settings: SharedSettings
    val disclosure: Disclosure
    val capture: ScreenCapture
    val control: Control?

    fun send(line: String): Boolean

    fun feedback(message: String)

    fun foreground(type: Int, active: Boolean)

    fun limitedTo(choice: FeatureChoice): FeatureHost
}

inline fun <reified T> FeatureHost.post(message: T): Boolean = send(DuetJson.encodeToString(message))

class Connection(val socket: SSLSocket, val input: InputStream, val output: OutputStream, val pc: PairedPc, val route: RouteKind, val from: Long = 0)

class NotificationControls(val page: String, val actions: List<Pair<String, String>>)

class Ongoing(val describe: (pcName: String) -> String?, val stopLabel: String, val stopAction: String, val controls: NotificationControls? = null)

class Shortcut(val id: String, val label: String, val action: String)

class QuickAction(val id: String, val label: String, val shownBy: String? = null, val activity: Class<out Activity>? = null, val open: (Context) -> PendingIntent)

class Copied(val manual: Boolean)

interface Control {
    val active: StateFlow<Boolean>
    val unavailable: StateFlow<String?>
    val copied: Flow<Copied>

    fun readClipboard(manual: Boolean, result: (ClipData?) -> Unit)

    fun prepare() = Unit

    suspend fun begin(): Boolean

    fun end()

    fun pointer(action: String, x: Float, y: Float)

    fun scroll(x: Float, y: Float, dx: Float, dy: Float)

    fun key(key: String)

    fun text(value: String)
}

interface Feature {
    val messageTypes: Set<String> get() = emptySet()
    val connectionTypes: Set<String> get() = emptySet()
    val streamTypes: Set<String> get() = emptySet()
    val actions: Set<String> get() = emptySet()
    val ongoing: Flow<Ongoing?> get() = flowOf(null)
    val control: Control? get() = null
    val home: Flow<FeatureHome> get() = flowOf(FeatureHome())
    val module: Module? get() = null
    val settings: List<SharedSetting> get() = emptyList()
    val quickActions: List<QuickAction> get() = emptyList()
    val shortcuts: List<Shortcut> get() = emptyList()

    fun start(scope: CoroutineScope) = Unit

    fun stop() = Unit

    fun refresh() = Unit

    fun focused(context: Context) = Unit

    fun connected(route: RouteKind) = Unit

    fun moved(route: RouteKind) = Unit

    fun disconnected() = Unit

    fun receive(type: String, body: JsonObject) = Unit

    fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit = { }

    fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit = { }

    fun perform(intent: Intent) = Unit

    fun share(context: Context, intent: Intent): Boolean = false
}
