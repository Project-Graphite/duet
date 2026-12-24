package com.projectgraphite.duet.feature.apps

import android.content.pm.LauncherApps
import android.content.res.Resources
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.Process
import android.os.UserHandle
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.media.appIcon
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

class AppsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val launcher = context.getSystemService(LauncherApps::class.java)
    @Volatile private var scope: CoroutineScope? = null
    private var announcing: Job? = null

    override val messageTypes = setOf("appList", "appIcons")

    private val changes = object : LauncherApps.Callback() {
        override fun onPackageAdded(packageName: String, user: UserHandle) = announce()

        override fun onPackageRemoved(packageName: String, user: UserHandle) = announce()

        override fun onPackageChanged(packageName: String, user: UserHandle) = announce()

        override fun onPackagesAvailable(packageNames: Array<String>, user: UserHandle, replacing: Boolean) = announce()

        override fun onPackagesUnavailable(packageNames: Array<String>, user: UserHandle, replacing: Boolean) = announce()
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        launcher.registerCallback(changes, Handler(Looper.getMainLooper()))
    }

    override fun stop() {
        launcher.unregisterCallback(changes)
        announcing?.cancel()
        scope = null
    }

    override fun connected(route: RouteKind) {
        host.post(AppsChanged())
    }

    override fun receive(type: String, body: JsonObject) {
        scope?.launch(Dispatchers.IO) {
            when (type) {
                "appList" -> host.post(AppListResult(body.decode<AppListRequest>().request, Build.VERSION.SDK_INT, installed()))
                "appIcons" -> {
                    val request = body.decode<AppIconsRequest>()
                    host.post(AppIconsResult(request.request, request.packages.take(MAX_ICONS).mapNotNull { name -> context.appIcon(name)?.let { name to it } }.toMap()))
                }
            }
        }
    }

    private fun installed() = sortedApps(
        launcher.getActivityList(null, Process.myUserHandle()).map { InstalledApp(it.applicationInfo.packageName, it.label.toString().take(MAX_APP_LABEL)) },
        Resources.getSystem().configuration.locales[0],
    )

    private fun announce() {
        announcing?.cancel()
        announcing = scope?.launch {
            delay(SETTLE_MILLIS)
            host.post(AppsChanged())
        }
    }

    private companion object {
        const val SETTLE_MILLIS = 1_000L
    }
}
