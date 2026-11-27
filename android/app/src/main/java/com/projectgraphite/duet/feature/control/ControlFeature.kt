package com.projectgraphite.duet.feature.control

import android.content.ClipData
import android.content.Intent
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.provider.Settings
import android.util.Log
import com.projectgraphite.duet.core.Control
import com.projectgraphite.duet.core.Copied
import com.projectgraphite.duet.core.Extra
import com.projectgraphite.duet.core.ExtraState
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.OneTimeGrants
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.withTimeoutOrNull
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicReference

class ControlFeature(private val host: FeatureHost) : Feature, Control {
    private val context = host.context
    private val main = Handler(Looper.getMainLooper())
    private val services = EnabledServices(context.packageName, ControlService::class.java.name)
    private val enabledByDuet = host.preferences.flag("controlEnabledByDuet", false)
    private val queued = AtomicInteger()
    private val pendingMove = AtomicReference<Spot?>()
    private val service = MutableStateFlow<ControlService?>(null)
    private val _copied = MutableSharedFlow<Copied>(extraBufferCapacity = 4)
    override val copied: Flow<Copied> = _copied.asSharedFlow()
    @Volatile private var inSession = false
    @Volatile private var watching = false

    private val _active = MutableStateFlow(false)
    override val active: StateFlow<Boolean> = _active.asStateFlow()

    private val switchesItself = MutableStateFlow(OneTimeGrants.secureSettings(context))

    override val control: Control get() = this

    override val home: Flow<FeatureHome> = combine(active, switchesItself) { running, setUp ->
        FeatureHome(
            extras = listOf(
                Extra(
                    "Control from your PC",
                    if (running || setUp) ExtraState.On else ExtraState.Off,
                    "This uses an Android accessibility service, Duet control, which can see the screen and tap and type. " +
                        "It acts only on what your PC sends and keeps nothing. While clipboard sync from phone to PC is on, it also notices when you copy and reads the clipboard only then. " +
                        "Once set up, Duet turns it on only while your PC is controlling the phone or phone-to-PC clipboard sync is on. " +
                        "If you turned it on yourself, turn it off in Accessibility settings.",
                    HomeAction("Accessibility settings") { context.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) },
                ),
            ),
        )
    }

    override fun start(scope: CoroutineScope) {
        if (enabledByDuet.state.value && !watching) switchOff("left on when Duet last stopped")
    }

    override fun refresh() {
        switchesItself.value = OneTimeGrants.secureSettings(context)
        if (watching) switchOn("clipboard sync from phone to PC is on")
    }

    override fun watchCopies(on: Boolean) {
        watching = on
        if (on) switchOn("clipboard sync from phone to PC is on") else if (!inSession && enabledByDuet.state.value) switchOff("clipboard sync from phone to PC is off")
    }

    fun attached(connected: ControlService) {
        service.value = connected
        _active.value = true
    }

    fun detached(disconnected: ControlService) {
        if (service.value !== disconnected) return
        service.value = null
        _active.value = false
    }

    override suspend fun begin(): Boolean {
        inSession = true
        if (active.value && services.lists(enabledList())) return true
        val stale = service.value
        if (!switchOn("a screen stream")) return false
        return withTimeoutOrNull(ENABLE_MILLIS) { service.first { it != null && it !== stale } } != null
    }

    override fun end() {
        inSession = false
        onService { it.release() }
        if (enabledByDuet.state.value && !watching) switchOff("the screen stream ended")
    }

    override fun pointer(action: String, x: Float, y: Float) {
        val at = Spot(x, y)
        if (action == "move") {
            if (pendingMove.getAndSet(at) == null) onService { target -> pendingMove.getAndSet(null)?.let { target.pointer("move", it) } }
            return
        }
        val moved = pendingMove.getAndSet(null)
        onService { target ->
            moved?.let { target.pointer("move", it) }
            target.pointer(action, at)
        }
    }

    override fun scroll(x: Float, y: Float, dx: Float, dy: Float) = onService { it.scroll(Spot(x, y), dx, dy) }

    override fun key(key: String) {
        if (key == "wake") return wake()
        onService {
            if (!it.key(key)) Log.i(LOG_TAG, "A control key had no effect on this phone")
            if (key == "copy" || key == "cut") copiedOnPhone(true)
        }
    }

    override fun text(value: String) = onService { if (!it.text(value)) Log.i(LOG_TAG, "Control text had no focused field to go to") }

    override fun readClipboard(result: (ClipData?) -> Unit) = onService { it.readClipboard(result) }

    fun copiedOnPhone(manual: Boolean) {
        _copied.tryEmit(Copied(manual))
    }

    private fun onService(action: (ControlService) -> Unit) {
        if (queued.incrementAndGet() > MAX_QUEUED) {
            queued.decrementAndGet()
            return
        }
        main.post {
            queued.decrementAndGet()
            service.value?.let(action)
        }
    }

    private fun switchOn(cause: String): Boolean {
        if (services.lists(enabledList())) return true
        if (!OneTimeGrants.secureSettings(context)) return false
        enabledByDuet.commit(true)
        write(services.with(enabledList()))
        Settings.Secure.putInt(context.contentResolver, Settings.Secure.ACCESSIBILITY_ENABLED, 1)
        Log.i(LOG_TAG, "Control service switched on: $cause")
        return true
    }

    private fun switchOff(cause: String) {
        if (OneTimeGrants.secureSettings(context)) {
            write(services.without(enabledList()))
            Log.i(LOG_TAG, "Control service switched off: $cause")
        }
        enabledByDuet.commit(false)
    }

    private fun enabledList(): String? = Settings.Secure.getString(context.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES)

    private fun write(list: String) = Settings.Secure.putString(context.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES, list)

    @Suppress("DEPRECATION")
    private fun wake() {
        context.getSystemService(PowerManager::class.java)
            .newWakeLock(PowerManager.SCREEN_BRIGHT_WAKE_LOCK or PowerManager.ACQUIRE_CAUSES_WAKEUP, "duet:wake")
            .acquire(WAKE_MILLIS)
    }

    private companion object {
        const val ENABLE_MILLIS = 3_000L
        const val WAKE_MILLIS = 1_000L
        const val MAX_QUEUED = 128
    }
}
