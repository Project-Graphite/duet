package com.projectgraphite.duet.feature.updates

import com.projectgraphite.duet.core.RouteKind
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.content.IntentCompat
import androidx.core.content.edit
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ABOUT
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.Connection
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.File
import java.io.IOException
import java.util.concurrent.atomic.AtomicBoolean

class UpdatesFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val notifications = FeatureNotifications(context, this)
    private val prefs = context.getSharedPreferences("updates", Context.MODE_PRIVATE)
    private val folder = File(context.cacheDir, "updates")
    private val file = File(folder, "duet.apk")
    private val receiving = AtomicBoolean(false)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var offered: UpdateOffer? = null
    @Volatile private var confirmation: Intent? = null
    @Volatile private var waiting: Job? = null

    private val _state = MutableStateFlow(installed())
    val state: StateFlow<UpdateState?> = _state.asStateFlow()

    val status = host.status

    override val messageTypes = setOf("appUpdate")
    override val connectionTypes = setOf("appUpdateGet")
    override val actions = setOf(INSTALL_STATUS)

    init {
        folder.deleteRecursively()
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun refresh() {
        if (_state.value?.phase == UpdatePhase.Ready) scope?.launch { install() }
    }

    override fun connected(route: RouteKind) {
        if (route == RouteKind.Away) stalled(context.getString(R.string.needs_local))
    }

    override fun moved(route: RouteKind) = connected(route)

    override fun disconnected() = stalled(context.getString(R.string.not_connected_to_pc))

    override fun receive(type: String, body: JsonObject) {
        if (host.connectedRoute.value == RouteKind.Away) return
        val next = offer(body.decode<AppUpdate>(), BuildConfig.VERSION_NAME) ?: return
        if (_state.value?.phase in BUSY) return
        offered = next
        _state.value = UpdateState(next.version, next.notes, UpdatePhase.Offered, size = next.size)
        if (prefs.getString(NOTIFIED, null) == next.version) return
        prefs.edit { putString(NOTIFIED, next.version) }
        notifications.show(
            NOTIFICATION_ID,
            NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Updates))
                .setSmallIcon(R.drawable.ic_stat_duet)
                .setContentTitle(context.getString(R.string.updates_update_to, next.version))
                .setContentText(context.getString(R.string.updates_new_duet))
                .setContentIntent(DuetNotifications.openPage(context, ABOUT))
                .setAutoCancel(true)
                .build(),
        )
    }

    override fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit {
        val version = body.decode<AppUpdateGet>().version
        return { download(it, version) }
    }

    override fun perform(intent: Intent) {
        when (val status = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION -> {
                confirmation = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_INTENT, Intent::class.java)!!.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                _state.update { it?.copy(phase = UpdatePhase.Ready, confirm = true) }
                confirm()
            }
            PackageInstaller.STATUS_SUCCESS -> _state.update { it?.copy(phase = UpdatePhase.Updated) }
            else -> {
                prefs.edit { remove(INSTALLING) }
                fail(installFailure(status))
            }
        }
    }

    fun update() {
        if (host.connectedRoute.value == RouteKind.Away) return host.feedback(context.getString(R.string.needs_local))
        val next = offered ?: return
        val linkScope = scope ?: return
        waiting?.cancel()
        confirmation = null
        _state.value = UpdateState(next.version, next.notes, UpdatePhase.Downloading, size = next.size)
        if (!host.post(AppUpdateFetch(next.version))) return fail(context.getString(R.string.not_connected_to_pc))
        waiting = linkScope.launch {
            delay(ANSWER_MILLIS)
            stalled(context.getString(R.string.updates_no_answer))
        }
    }

    fun confirm() {
        if (host.connectedRoute.value == RouteKind.Away) return host.feedback(context.getString(R.string.needs_local))
        confirmation?.let(context::startActivity)
    }

    fun seen() = _state.update { it?.takeIf { state -> state.phase != UpdatePhase.Updated } }

    private fun installed(): UpdateState? {
        val installing = prefs.getString(INSTALLING, null) ?: return null
        prefs.edit { remove(INSTALLING) }
        return if (installing == BuildConfig.VERSION_NAME) UpdateState(installing, "", UpdatePhase.Updated) else null
    }

    private fun download(connection: Connection, version: String) {
        val next = offered?.takeIf { it.version == version && _state.value?.phase == UpdatePhase.Downloading } ?: return
        if (!receiving.compareAndSet(false, true)) return
        waiting?.cancel()
        val reason = try {
            connection.socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
            folder.mkdirs()
            val matches = file.outputStream().use { output ->
                copyChecked(connection.input, output, next.size, next.sha256) { received ->
                    val percent = (received * 100 / next.size).toInt()
                    if (percent != _state.value?.percent) _state.update { it?.copy(percent = percent, received = received) }
                }
            }
            if (matches) null else context.getString(R.string.updates_mismatch)
        } catch (failed: IOException) {
            context.getString(R.string.updates_download_stopped)
        } finally {
            receiving.set(false)
        }
        if (reason != null) {
            file.delete()
            return fail(reason)
        }
        _state.update { it?.copy(phase = UpdatePhase.Ready) }
        install()
    }

    private fun install() {
        if (host.connectedRoute.value == RouteKind.Away) return
        val ready = _state.value?.takeIf { it.phase == UpdatePhase.Ready && !it.confirm } ?: return
        if (!context.packageManager.canRequestPackageInstalls()) {
            _state.value = ready.copy(allowed = false)
            return
        }
        if (!_state.compareAndSet(ready, ready.copy(phase = UpdatePhase.Installing, allowed = true))) return
        notifications.cancel(NOTIFICATION_ID)
        prefs.edit { putString(INSTALLING, ready.version) }
        try {
            val installer = context.packageManager.packageInstaller
            val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply {
                setAppPackageName(context.packageName)
                setSize(file.length())
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
            }
            val id = installer.createSession(params)
            installer.openSession(id).use { session ->
                session.openWrite("duet.apk", 0, file.length()).use { output ->
                    file.inputStream().use { it.copyTo(output) }
                    session.fsync(output)
                }
                session.commit(
                    PendingIntent.getBroadcast(
                        context, id, Intent(context, ActionReceiver::class.java).setAction(INSTALL_STATUS),
                        PendingIntent.FLAG_UPDATE_CURRENT or if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) PendingIntent.FLAG_MUTABLE else 0,
                    ).intentSender,
                )
            }
        } catch (failed: IOException) {
            prefs.edit { remove(INSTALLING) }
            fail(context.getString(R.string.updates_android_refused_file))
        } finally {
            file.delete()
        }
    }

    private fun stalled(reason: String) {
        if (!receiving.get() && _state.value?.phase == UpdatePhase.Downloading) fail(reason)
    }

    private fun fail(reason: String) = _state.update { it?.copy(phase = UpdatePhase.Failed, percent = 0, reason = reason, confirm = false) }

    private fun installFailure(status: Int) = when (status) {
        PackageInstaller.STATUS_FAILURE_ABORTED -> context.getString(R.string.updates_failure_cancelled)
        PackageInstaller.STATUS_FAILURE_BLOCKED -> context.getString(R.string.updates_failure_blocked)
        PackageInstaller.STATUS_FAILURE_CONFLICT -> context.getString(R.string.updates_failure_conflict)
        PackageInstaller.STATUS_FAILURE_INCOMPATIBLE -> context.getString(R.string.updates_failure_incompatible)
        PackageInstaller.STATUS_FAILURE_INVALID -> context.getString(R.string.updates_failure_invalid)
        PackageInstaller.STATUS_FAILURE_STORAGE -> context.getString(R.string.updates_failure_storage)
        else -> context.getString(R.string.updates_failure_refused)
    }

    private companion object {
        const val NOTIFICATION_ID = 1
        const val NOTIFIED = "notified"
        const val INSTALLING = "installing"
        const val INSTALL_STATUS = "com.projectgraphite.duet.INSTALL_STATUS"
        const val ANSWER_MILLIS = 30_000L
        const val TRANSFER_TIMEOUT_MILLIS = 30_000
        val BUSY = setOf(UpdatePhase.Downloading, UpdatePhase.Ready, UpdatePhase.Installing)
    }
}
