package com.projectgraphite.duet.feature.control

import android.content.ClipData
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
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
import com.projectgraphite.duet.feature.clipboard.CLIPBOARD_MODE
import com.projectgraphite.duet.feature.clipboard.ClipboardMode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicReference

class ControlFeature(private val host: FeatureHost) : Feature, Control {
    private val context = host.context
    private val main = Handler(Looper.getMainLooper())
    private val component = ComponentName(context, ControlService::class.java)
    private val services = EnabledServices(context.packageName, ControlService::class.java.name)
    private val enabledByDuet = host.preferences.flag("controlEnabledByDuet", false)
    private val queued = AtomicInteger()
    private val pendingMove = AtomicReference<Spot?>()
    @Volatile private var service: ControlService? = null
    private val _copied = MutableSharedFlow<Copied>(extraBufferCapacity = 4)
    override val copied: Flow<Copied> = _copied.asSharedFlow()
    @Volatile private var started = false
    @Volatile private var inSession = false
    @Volatile private var watchesCopies = false
    private val retry = Runnable { refresh() }
    private var unhiddenAt = 0L
    private val bankingSafe get() = host.settings.isOn(BANKING_SAFE)
    val copyWatching get() = watchesCopies && active.value && !bankingSafe

    private val _active = MutableStateFlow(false)
    override val active: StateFlow<Boolean> = _active.asStateFlow()

    private val _unavailable = MutableStateFlow<String?>(null)
    override val unavailable: StateFlow<String?> = _unavailable.asStateFlow()

    private val switchesItself = MutableStateFlow(OneTimeGrants.secureSettings(context))

    override val control: Control get() = this
    override val settings = listOf(bankingSafeSetting)

    override val home: Flow<FeatureHome> =
        combine(active, switchesItself, host.settings.on(BANKING_SAFE)) { running, setUp, safe ->
            FeatureHome(
                extras = listOf(
                    Extra(
                        "Control from your PC",
                        if (running || setUp) ExtraState.On else ExtraState.Off,
                        if (safe && !setUp) BANKING_CONTROL_HELP
                        else "This uses an Android accessibility service, Duet control, which can see the screen and tap and type. " +
                            "It acts only on what your PC sends and keeps nothing. " +
                            if (safe) "Duet turns it on only while your PC is controlling the phone."
                            else "While clipboard sync from phone to PC is on, it also notices when you copy and reads the clipboard only then. " +
                                "Once set up, Duet turns it on only while your PC is controlling the phone or phone-to-PC clipboard sync is on. " +
                                "If you turned it on yourself, turn it off in Accessibility settings.",
                        if (safe) null else HomeAction("Accessibility settings") {
                            context.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                        },
                    ),
                ),
            )
        }

    @Synchronized
    override fun start(scope: CoroutineScope) {
        started = true
        refresh()
        scope.launch {
            host.settings.values.map { it[BANKING_SAFE] to it[CLIPBOARD_MODE] }.distinctUntilChanged().collect { refresh() }
        }
    }

    @Synchronized
    override fun stop() {
        started = false
        end()
    }

    @Synchronized
    override fun refresh() {
        reconcile()
    }

    @Synchronized
    fun attached(connected: ControlService) {
        service = connected
        if (bankingSafe || started) reconcile(attaching = true) else _active.value = true
    }

    @Synchronized
    fun detached(disconnected: ControlService) {
        if (service !== disconnected) return
        service = null
        _active.value = false
    }

    override suspend fun begin(): Boolean {
        val hidden = context.packageManager.getComponentEnabledSetting(component) == PackageManager.COMPONENT_ENABLED_STATE_DISABLED
        synchronized(this) {
            if (!started) return false
            inSession = true
            if (!reconcile()) return false
        }
        return withTimeoutOrNull(if (hidden) UNHIDE_MILLIS else ENABLE_MILLIS) { active.first { it } } == true && inSession
    }

    @Synchronized
    override fun end() {
        inSession = false
        pendingMove.set(null)
        service?.let { main.post(it::release) }
        reconcile()
    }

    private fun reconcile(attaching: Boolean = false): Boolean {
        val safe = bankingSafe
        val granted = OneTimeGrants.secureSettings(context)
        switchesItself.value = granted
        _unavailable.value = BANKING_CONTROL_HELP.takeIf { safe && !granted }
        val enabled = enabledList()
        val listed = services.lists(enabled)
        val owned = enabledByDuet.state.value
        val mode = if (started) ClipboardMode.of(host.settings.value(CLIPBOARD_MODE)) else ClipboardMode.Off
        val policy = controlPolicy(safe, inSession, mode, granted, listed && !owned)
        watchesCopies = policy.watchCopies
        if (policy.serviceOn) {
            showComponent(true)
            if (!listed) {
                service = null
                _active.value = false
                main.removeCallbacks(retry)
                if (SystemClock.uptimeMillis() - unhiddenAt < UNHIDE_MILLIS) main.postDelayed(retry, 200)
                return switchOn(enabled)
            }
            _active.value = service != null
            return true
        }

        _active.value = false
        if (safe || owned) {
            if (safe) {
                if (attaching || !owned || !granted) service?.disableSelf()
                service = null
            }
            val remaining = enabledList()
            val removed = !services.lists(remaining) || granted && write(services.without(remaining))
            if (owned && (removed || !safe)) enabledByDuet.commit(false)
        }
        showComponent(!safe)
        return false
    }

    private fun showComponent(visible: Boolean) {
        val manager = context.packageManager
        val state = if (visible) PackageManager.COMPONENT_ENABLED_STATE_DEFAULT else PackageManager.COMPONENT_ENABLED_STATE_DISABLED
        if (manager.getComponentEnabledSetting(component) != state) {
            if (visible) unhiddenAt = SystemClock.uptimeMillis()
            manager.setComponentEnabledSetting(component, state, PackageManager.DONT_KILL_APP)
        }
    }

    override fun pointer(action: String, x: Float, y: Float) {
        val at = Spot(x, y)
        if (action == "move") {
            if (pendingMove.getAndSet(at) == null) onService { target ->
                pendingMove.getAndSet(null)?.takeIf { canControl }?.let { target.pointer("move", it) }
            }
            return
        }
        val moved = pendingMove.getAndSet(null)
        onInput { target ->
            moved?.let { target.pointer("move", it) }
            target.pointer(action, at)
        }
    }

    override fun scroll(x: Float, y: Float, dx: Float, dy: Float) = onInput { it.scroll(Spot(x, y), dx, dy) }

    override fun key(key: String) {
        if (key == "wake") {
            if (canControl) wake()
            return
        }
        onInput {
            if (!it.key(key)) Log.i(LOG_TAG, "A control key had no effect on this phone")
            if (key == "copy" || key == "cut") copiedOnPhone(true)
        }
    }

    override fun text(value: String) = onInput { if (!it.text(value)) Log.i(LOG_TAG, "Control text had no focused field to go to") }

    override fun readClipboard(manual: Boolean, result: (ClipData?) -> Unit) = onService { target ->
        val allowed = { service === target && active.value && (if (manual) canControl else copyWatching) }
        if (allowed()) target.readClipboard(allowed, result)
    }

    fun copiedOnPhone(manual: Boolean) {
        if (manual || copyWatching) _copied.tryEmit(Copied(manual))
    }

    private val canControl get() = started && active.value && (!bankingSafe || inSession && switchesItself.value)

    private fun onInput(action: (ControlService) -> Unit) = onService { if (canControl) action(it) }

    private fun onService(action: (ControlService) -> Unit) {
        if (queued.incrementAndGet() > MAX_QUEUED) {
            queued.decrementAndGet()
            return
        }
        main.post {
            queued.decrementAndGet()
            service?.let(action)
        }
    }

    private fun switchOn(enabled: String?): Boolean {
        if (!enabledByDuet.state.value) enabledByDuet.commit(true)
        return write(services.with(enabled)) &&
            Settings.Secure.putInt(context.contentResolver, Settings.Secure.ACCESSIBILITY_ENABLED, 1)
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
        const val UNHIDE_MILLIS = 10_000L
        const val WAKE_MILLIS = 1_000L
        const val MAX_QUEUED = 128
    }
}
