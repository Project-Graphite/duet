@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.core

import android.content.Intent
import android.provider.Settings
import android.util.Log
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonObject

@Serializable
data class WirelessDebuggingRequest(val on: Boolean, val id: String? = null)

@Serializable
data class WirelessDebuggingState(
    val on: Boolean,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val port: Int? = null,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val error: String? = null,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val id: String? = null,
    val t: String = "wirelessDebuggingState",
)

class WirelessDebuggingRequests(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val wireless = WirelessSettingsOwner.of(context)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var wirelessJob: Job? = null
    private val needsNetworkAllow = MutableStateFlow(false)

    override val messageTypes = setOf("wirelessDebugging")

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        wireless.restoreIfNeeded()
    }

    override fun stop() {
        wirelessJob?.cancel()
        wirelessJob = null
        wireless.restoreIfNeeded()
        allowed()
        scope = null
    }

    override fun connected(route: RouteKind) {
        scope?.let { wireless.sessionConnected(host.connectedPc.value?.id, route, it) }
    }

    override fun moved(route: RouteKind) = connected(route)

    override fun disconnected() {
        allowed()
        wirelessJob?.cancel()
        wirelessJob = null
        scope?.let { wireless.sessionEnded(it) } ?: wireless.restoreIfNeeded()
    }

    fun allowed() {
        needsNetworkAllow.value = false
        notifications.cancel(NETWORK_ALLOW_ID)
    }

    override fun receive(type: String, body: JsonObject) {
        val request = body.decode<WirelessDebuggingRequest>()
        val pc = host.connectedPc.value ?: return
        val linkScope = scope ?: return
        val sessionEpoch = wireless.currentEpoch
        if (!request.on) {
            wirelessJob?.cancel()
            wirelessJob = null
            wireless.release(MIRROR_HOLDER)
            allowed()
            Log.i(LOG_TAG, "Wireless debugging restored on PC request")
            return
        }
        wirelessJob?.cancel()
        wirelessJob = linkScope.launch {
            val onWifi = host.connectedRoute.value == RouteKind.WiFi
            when (val result = wireless.enable(MIRROR_HOLDER, pc.id, sessionEpoch, onWifi, linkScope)) {
                is WirelessResult.Ready -> {
                    allowed()
                    Log.i(LOG_TAG, "Wireless debugging ready on port ${result.port}")
                    if (wireless.isCurrent(sessionEpoch)) host.post(WirelessDebuggingState(true, port = result.port, id = request.id))
                }
                is WirelessResult.Failed -> {
                    if (result.error == "network-not-allowed") {
                        needsNetworkAllow.value = true
                        showNetworkAllowNotification()
                    }
                    if (wireless.isCurrent(sessionEpoch)) host.post(WirelessDebuggingState(false, error = result.error, id = request.id))
                }
            }
        }
    }

    private fun showNetworkAllowNotification() {
        notifications.show(
            NETWORK_ALLOW_ID,
            NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Requests))
                .setSmallIcon(R.drawable.ic_stat_duet)
                .setContentTitle(context.getString(R.string.screen_allow_title))
                .setContentText(context.getString(R.string.screen_allow_text))
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setCategory(NotificationCompat.CATEGORY_STATUS)
                .setContentIntent(DuetNotifications.openPage(context, SHARING))
                .setAutoCancel(true)
                .build(),
        )
    }

    override val home: Flow<FeatureHome> = needsNetworkAllow.map { networkAllow ->
        FeatureHome(
            waiting = if (networkAllow) {
                Waiting(
                    context.getString(R.string.screen_allow_network_once),
                    HomeAction(context.getString(R.string.screen_developer_options)) {
                        allowed()
                        scope?.let { wireless.approveNetwork(it) }
                        val intent = Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                        if (intent.resolveActivity(context.packageManager) != null) context.startActivity(intent)
                        else context.startActivity(Intent(Settings.ACTION_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                    },
                )
            } else null,
        )
    }

    private companion object {
        const val NETWORK_ALLOW_ID = 1
        const val MIRROR_HOLDER = "mirror"
    }
}
