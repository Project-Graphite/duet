package com.projectgraphite.duet.feature.grants

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.R
import android.app.AppOpsManager
import android.app.NotificationManager
import android.os.Build
import android.os.Environment
import android.content.Intent
import android.provider.Settings
import androidx.core.net.toUri
import com.projectgraphite.duet.core.Extra
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.OneTimeGrants
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.feature.screen.WirelessSettingsOwner
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

class GrantsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val ops = context.getSystemService(AppOpsManager::class.java)
    private val owner = WirelessSettingsOwner.of(context)
    private val legacy = LegacyWireless(owner)
    private val watcher = AppOpsManager.OnOpChangedListener { _, _ -> scope?.launch { refresh() } }
    @Volatile private var scope: CoroutineScope? = null

    private val _grants by lazy { MutableStateFlow(read()) }
    val grants: StateFlow<Grants> by lazy { _grants.asStateFlow() }

    override val messageTypes = setOf("checkGrants", "enableWirelessDebugging", "disableWirelessDebugging")

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        if (host.preferences.takeLegacy("wirelessDebuggingByDuet") == true) owner.restoreWifiLeftOnBeforeSnapshots()
        legacy.disable()
        listOf(OneTimeGrants.PROJECT_MEDIA, AppOpsManager.OPSTR_SYSTEM_ALERT_WINDOW, "android:request_install_packages").forEach { ops.startWatchingMode(it, context.packageName, watcher) }
        scope.launch { host.control?.active?.collect { refresh() } }
        scope.launch { grants.drop(1).collect { host.post(it) } }
    }

    override fun stop() {
        ops.stopWatchingMode(watcher)
        legacy.disable()
        scope = null
    }

    override fun refresh() {
        _grants.value = read()
    }

    override fun connected(route: RouteKind) {
        if (route == RouteKind.Away) legacy.disable()
        sendGrants()
    }

    override fun moved(route: RouteKind) {
        if (route == RouteKind.Away) legacy.disable()
    }

    private fun sendGrants() {
        refresh()
        host.post(grants.value)
    }

    override fun disconnected() = legacy.disable()

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "checkGrants" -> sendGrants()
            "enableWirelessDebugging" -> scope?.let { linkScope ->
                refresh()
                val sessionEpoch = owner.currentEpoch
                val pcId = host.connectedPc.value?.id
                linkScope.launch {
                    val port = if (pcId != null && grants.value.legacyWireless && host.connectedRoute.value == RouteKind.WiFi) legacy.enable(pcId, sessionEpoch, linkScope) else null
                    if (owner.isCurrent(sessionEpoch)) host.post(AdbPort(port))
                }
            }
            "disableWirelessDebugging" -> if (host.connectedRoute.value != RouteKind.Away) legacy.disable()
        }
    }

    override val home: Flow<FeatureHome> by lazy {
        combine(grants, host.connectedRoute) { granted, route ->
            FeatureHome(
                extras = listOf(
                    Extra(context.getString(R.string.grants_no_prompt_title), extraState(granted.projectMedia, granted.secureSettings), context.getString(if (route == RouteKind.Away) R.string.needs_local else R.string.grants_no_prompt_detail)),
                    Extra(
                        context.getString(R.string.grants_anytime_title),
                        extraState(granted.overlay, granted.secureSettings),
                        context.getString(if (route == RouteKind.Away) R.string.needs_local else R.string.grants_anytime_detail), if (granted.overlay || route == RouteKind.Away) null else HomeAction(context.getString(R.string.grants_allow_in_settings)) {
                            context.startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, "package:${context.packageName}".toUri()).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                        },
                    ),
                ),
            )
        }
    }

    private fun extraState(granted: Boolean, setUp: Boolean) = when {
        granted -> ExtraState.On
        setUp -> ExtraState.Reset
        else -> ExtraState.Off
    }

    private fun read(): Grants {
        val projectMedia = OneTimeGrants.projectMedia(context)
        val overlay = OneTimeGrants.overlay(context)
        val secureSettings = OneTimeGrants.secureSettings(context)
        return Grants(
            projectMedia, overlay, secureSettings, host.control?.active?.value == true, secureSettings && !(projectMedia && overlay),
            context.packageManager.canRequestPackageInstalls(),
            context.getSystemService(NotificationManager::class.java).isNotificationPolicyAccessGranted,
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && Environment.isExternalStorageManager(),
        )
    }
}
