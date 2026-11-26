package com.projectgraphite.duet.core

import android.content.Context
import android.content.Intent
import androidx.compose.runtime.Composable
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

interface FeatureHost {
    val context: Context
    val preferences: AppPreferences
    val connectedPc: StateFlow<PairedPc?>
    val connectedOverBluetooth: StateFlow<Boolean>

    fun send(line: String): Boolean

    fun foreground(type: Int, active: Boolean)

    fun holdWifi(holder: Any, held: Boolean)
}

inline fun <reified T> FeatureHost.post(message: T): Boolean = send(DuetJson.encodeToString(message))

class Connection(val socket: SSLSocket, val input: InputStream, val output: OutputStream, val pc: PairedPc, val overBluetooth: Boolean)

class Ongoing(val describe: (pcName: String) -> String?, val stopLabel: String, val stopAction: String)

enum class HomeSlot { Card, Setup, Connections, Settings }

interface Feature {
    val messageTypes: Set<String> get() = emptySet()
    val connectionTypes: Set<String> get() = emptySet()
    val streamTypes: Set<String> get() = emptySet()
    val actions: Set<String> get() = emptySet()
    val ongoing: Flow<Ongoing?> get() = flowOf(null)

    fun start(scope: CoroutineScope) = Unit

    fun stop() = Unit

    fun refresh() = Unit

    fun connected(overBluetooth: Boolean) = Unit

    fun disconnected() = Unit

    fun receive(type: String, body: JsonObject) = Unit

    fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit = { }

    fun stream(type: String, body: JsonObject): suspend (Stream) -> Unit = { }

    fun perform(intent: Intent) = Unit

    fun share(context: Context, intent: Intent): Boolean = false

    @Composable
    fun cardStatus(connected: Boolean): String? = null

    fun homeRows(slot: HomeSlot, connected: Boolean, resumeCount: Int): List<@Composable () -> Unit> = emptyList()
}
