package com.projectgraphite.duet.feature.pcscreen

import android.app.KeyguardManager
import android.hardware.biometrics.BiometricManager
import android.hardware.biometrics.BiometricPrompt
import android.os.Build
import android.os.Bundle
import android.os.CancellationSignal
import android.provider.Settings
import android.view.KeyCharacterMap
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.Surface
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.imePadding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.lifecycleScope
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.ui.design.DuetTheme
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class PcScreenActivity : ComponentActivity() {
    private val screen by lazy { feature<PcScreenFeature>() }
    private var viewer: PcScreenSurface? = null
    private var surface by mutableStateOf<Surface?>(null)
    private var localStatus by mutableStateOf<String?>(null)
    private var authorizing by mutableStateOf(false)
    private var wanted by mutableStateOf<List<String>?>(null)
    private val modifiers = PcModifiers()
    private var modifierStates by mutableStateOf(modifiers.states)
    private var menu by mutableStateOf(false)
    private var touches by mutableIntStateOf(0)
    private var reducedMotion by mutableStateOf(false)
    private var imeVisible = false
    private var pending: PcScreenAuthorization? = null
    private var authenticated: PcScreenAuthorization? = null
    private var biometric: CancellationSignal? = null
    private var probe by mutableStateOf<Job?>(null)
    private var deadKey = 0
    private var physicalWinAlone = false
    private var resumed = false
    private var autoStart = false
    private val credential = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        authResult(it.resultCode == RESULT_OK)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
        autoStart = savedInstanceState == null
        setContent { DuetTheme(dark = true, reducedMotion = reducedMotion) { Viewer() } }
    }

    override fun onStart() {
        super.onStart()
        LinkService.showUi(this)
    }

    override fun onResume() {
        super.onResume()
        resumed = true
        reducedMotion = Settings.Global.getFloat(contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) == 0f
        fullScreen()
        continueWhenReady()
    }

    override fun onPause() {
        resumed = false
        if (probe != null || authenticated != null) {
            probe?.cancel()
            probe = null
            authenticated = null
            authorizing = false
        }
        stopViewing()
        super.onPause()
    }

    override fun onStop() {
        if (authenticated != null) {
            authenticated = null
            authorizing = false
        }
        if (!authorizing) LinkService.hideUi(this)
        super.onStop()
    }

    override fun onDestroy() {
        pending = null
        authenticated = null
        biometric?.cancel()
        LinkService.hideUi(this)
        super.onDestroy()
    }

    private fun fullScreen() {
        WindowCompat.getInsetsController(window, window.decorView).apply {
            systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            hide(WindowInsetsCompat.Type.systemBars())
        }
    }

    private fun stopViewing() {
        screen.stop(this)
        clearKeyboard()
        menu = false
    }

    private fun releaseModifiers() {
        modifiers.reset()
        modifierStates = modifiers.states
    }

    private fun clearKeyboard() {
        releaseModifiers()
        physicalWinAlone = false
        deadKey = 0
        viewer?.hideKeyboard()
    }

    private fun surfaceChanged(next: Surface?) {
        surface = next
        if (next == null) stopViewing()
        else continueWhenReady()
    }

    private fun continueWhenReady() {
        val target = surface?.takeIf { it.isValid && resumed } ?: return
        val authorization = authenticated
        if (authorization == null) {
            if (autoStart) {
                autoStart = false
                if (screen.state.value.advertisement?.enabled == true && screen.state.value.monitors.isNotEmpty()) authenticate()
            }
            return
        }
        authenticated = null
        connect(authorization, target, restart = false)
    }

    private fun connect(authorization: PcScreenAuthorization, target: Surface, restart: Boolean) {
        if (probe != null) return
        localStatus = null
        probe = lifecycleScope.launch {
            try {
                val limits = withContext(Dispatchers.IO) { screen.limits(authorization) }
                localStatus = when {
                    target !== surface || !target.isValid -> pcScreenReason("unavailable")
                    limits == null -> "This phone can’t decode ${authorization.monitors.joinToString(" and ") { it.name }}."
                    restart -> screen.restart(this@PcScreenActivity, authorization, target, limits, mode)?.let(::pcScreenReason)
                    else -> screen.begin(this@PcScreenActivity, authorization, target, limits, mode)?.let(::pcScreenReason)
                }
                if (localStatus == null) {
                    wanted = authorization.shown
                    menu = false
                }
            } finally {
                probe = null
                authorizing = false
            }
        }
    }

    private val mode get() = if (screen.trackpad.state.value) PcInputMode.Trackpad else PcInputMode.Touch

    private fun switchDisplays(displays: List<String>?) {
        val authorization = screen.authorize(displays) ?: run {
            localStatus = pcScreenReason("monitor-lost")
            return
        }
        val target = surface?.takeIf { resumed && it.isValid } ?: return
        connect(authorization, target, restart = true)
    }

    @Suppress("DEPRECATION")
    private fun authenticate(displays: List<String>? = wanted) {
        if (!resumed || surface?.isValid != true || authorizing) return
        val authorization = screen.authorize(displays) ?: run {
            localStatus = pcScreenReason(if (displays == null) "unavailable" else "monitor-lost")
            return
        }
        stopViewing()
        wanted = authorization.shown
        val keyguard = getSystemService(KeyguardManager::class.java)
        if (!keyguard.isDeviceSecure) {
            localStatus = PC_SCREEN_NO_LOCK
            return
        }
        localStatus = null
        pending = authorization
        authorizing = true
        if (Build.VERSION.SDK_INT >= 30) {
            val signal = CancellationSignal()
            biometric = signal
            BiometricPrompt.Builder(this)
                .setTitle("Unlock PC screen")
                .setAllowedAuthenticators(BiometricManager.Authenticators.BIOMETRIC_STRONG or BiometricManager.Authenticators.DEVICE_CREDENTIAL)
                .build()
                .authenticate(signal, mainExecutor, object : BiometricPrompt.AuthenticationCallback() {
                    override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) = authResult(true)
                    override fun onAuthenticationError(errorCode: Int, errString: CharSequence) = authResult(false)
                })
        } else {
            val intent = keyguard.createConfirmDeviceCredentialIntent("Unlock PC screen", null)
            if (intent == null) authResult(false) else credential.launch(intent)
        }
    }

    private fun authResult(granted: Boolean) {
        val authorization = pending ?: return
        pending = null
        biometric = null
        val started = lifecycle.currentState.isAtLeast(Lifecycle.State.STARTED)
        if (granted && started) {
            authenticated = authorization
            continueWhenReady()
        } else {
            authorizing = false
            if (!granted) localStatus = pcScreenReason("declined")
            if (!started) LinkService.hideUi(this)
        }
    }

    private fun key(name: String, held: Set<String> = emptySet()) {
        screen.send(this, PcKey(name, (modifiers.take() + held).distinct().filter { it != name }))
        modifierStates = modifiers.states
    }

    private fun text(value: String) {
        if (modifierStates.isNotEmpty()) {
            pcTextKey(value)?.let { return key(it) }
        }
        pcTextInput(value, { screen.send(this, PcText(it)) }, { key(it) })
        modifiers.clearArmed()
        modifierStates = modifiers.states
    }

    private fun stripKey(name: String) {
        if (modifiers.sendsKey(name)) return key(name)
        modifiers.tap(name)
        modifierStates = modifiers.states
    }

    private fun cancelStart() {
        val signal = biometric
        if (signal == null) finish() else signal.cancel()
    }

    override fun dispatchTouchEvent(event: MotionEvent): Boolean {
        if (event.actionMasked == MotionEvent.ACTION_DOWN) touches++
        return super.dispatchTouchEvent(event)
    }

    private fun keyboard(up: Boolean) {
        if (up) {
            menu = false
            viewer?.showKeyboard()
        } else if (imeVisible) viewer?.hideKeyboard()
        else menu = true
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean = physical(event) || super.dispatchKeyEvent(event)

    @Suppress("DEPRECATION")
    private fun physical(event: KeyEvent): Boolean {
        if (!resumed || !screen.state.value.showing) return false
        if (event.action == KeyEvent.ACTION_MULTIPLE) {
            val characters = event.characters ?: return false
            text(characters)
            return true
        }
        if (event.keyCode == KeyEvent.KEYCODE_META_LEFT || event.keyCode == KeyEvent.KEYCODE_META_RIGHT) {
            if (event.action == KeyEvent.ACTION_DOWN && event.repeatCount == 0)
                physicalWinAlone = !event.isCtrlPressed && !event.isAltPressed && !event.isShiftPressed
            if (event.action == KeyEvent.ACTION_UP && physicalWinAlone) {
                physicalWinAlone = false
                key("win")
            }
            return true
        }
        if (event.action == KeyEvent.ACTION_DOWN) physicalWinAlone = false
        val held = buildSet {
            if (event.isCtrlPressed) add("ctrl")
            if (event.isAltPressed) add("alt")
            if (event.isShiftPressed) add("shift")
            if (event.isMetaPressed) add("win")
        }
        val name = pcKeyName(event.keyCode) ?: if (modifierStates.isNotEmpty() || held.any { it != "shift" }) pcChordKey(event.keyCode) else null
        if (name != null) {
            if (event.action == KeyEvent.ACTION_DOWN) key(name, held)
            return true
        }
        if (KeyEvent.isModifierKey(event.keyCode)) return true
        val unicode = event.unicodeChar
        if (unicode == 0 || Character.isISOControl(unicode)) return false
        if (event.action == KeyEvent.ACTION_DOWN) {
            if (unicode and KeyCharacterMap.COMBINING_ACCENT != 0) {
                deadKey = unicode and KeyCharacterMap.COMBINING_ACCENT_MASK
            } else {
                val combined = if (deadKey == 0) 0 else KeyCharacterMap.getDeadChar(deadKey, unicode)
                if (combined != 0) text(String(Character.toChars(combined)))
                else if (deadKey != 0) text(String(Character.toChars(deadKey)) + String(Character.toChars(unicode)))
                else text(String(Character.toChars(unicode)))
                deadKey = 0
            }
        }
        return true
    }

    @Composable
    private fun Viewer() {
        val state by screen.state.collectAsState()
        val trackpad by screen.trackpad.state.collectAsState()
        val settings by screen.settingValues.collectAsState()
        val soundOn by screen.sound.state.collectAsState()
        val selectedMode = if (trackpad) PcInputMode.Trackpad else PcInputMode.Touch
        val density = LocalDensity.current
        val imeBottom = WindowInsets.ime.getBottom(density)
        val keyboardVisible = imeBottom > 0
        val stripHeight = with(density) { 45.dp.roundToPx() }
        var hint by remember { mutableStateOf<PcInputMode?>(null) }
        val layout = remember(state.displays) { pcLayout(state.displays) }
        SideEffect { imeVisible = keyboardVisible }
        BackHandler {
            when (pcBackAction(keyboardVisible, menu, state.requested)) {
                PcBackAction.HideKeyboard -> viewer?.hideKeyboard()
                PcBackAction.CloseDrawer -> menu = false
                PcBackAction.OpenDrawer -> menu = true
                PcBackAction.Finish -> finish()
            }
        }
        LaunchedEffect(state.requested, state.showing) {
            if (!state.showing) clearKeyboard()
            if (!state.requested) menu = false
            if (state.requested) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            else window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
        LaunchedEffect(keyboardVisible) {
            if (!keyboardVisible) releaseModifiers()
        }
        LaunchedEffect(state.showing, selectedMode) {
            val seen = if (selectedMode == PcInputMode.Trackpad) screen.trackpadHint else screen.touchHint
            if (state.showing && !seen.state.value) {
                seen.set(true)
                hint = selectedMode
            }
        }
        Box(Modifier.fillMaxSize()) {
            AndroidView(
                factory = { context ->
                    PcScreenSurface(context, ::surfaceChanged,
                        PcGestureSink { action, button, x, y, dx, dy -> screen.gesture(this@PcScreenActivity, action, button, x, y, dx, dy) },
                        ::keyboard, ::text, { key(it) }, ::physical).also { viewer = it }
                },
                modifier = Modifier.fillMaxSize(),
                update = {
                    it.display(state.video, layout, state.showing, selectedMode, state.cursor)
                    it.keyboardInset(if (state.showing && keyboardVisible) imeBottom + stripHeight else 0)
                },
            )
            if (!state.showing && state.video == null) {
                pcPreSessionCard(
                    screen.pcName ?: "your PC", authorizing, state.requested, state.reconnecting,
                    state.advertisement?.enabled, state.monitors.isNotEmpty(), localStatus ?: state.line,
                )?.let { card ->
                    PcPreSessionPanel(card, if (state.together) emptyList() else state.monitors, wanted?.singleOrNull(), ::cancelStart, { finish() }) { display ->
                        authenticate(display?.let(::listOf) ?: wanted)
                    }
                }
            }
            PcStreamTransition(!state.showing && (state.reconnecting || state.video != null), state.line, state.reconnecting) { finish() }
            PcGestureHint(hint?.takeIf { state.showing && !menu && !keyboardVisible }?.let(::pcHintText)) { hint = null }
            if (state.showing && keyboardVisible) {
                PcKeyStrip(modifierStates, state.elevated, ::stripKey, { screen.sas(this@PcScreenActivity) }, { viewer?.hideKeyboard() }, Modifier.align(Alignment.BottomCenter).imePadding())
            }
            PcDrawerHandle(state.showing && !menu && !keyboardVisible, touches) { menu = true }
            PcSessionDrawer(
                state.requested && menu,
                PcDrawerData(state, screen.pcName, state.away, selectedMode, viewer?.framing ?: PcFramingInfo(), screen.qualityChoices, settings["pcScreen.quality"], soundOn, probe != null, localStatus),
                PcDrawerActions(
                    close = { menu = false },
                    setMode = { option ->
                        screen.trackpad.set(option == PcInputMode.Trackpad)
                        screen.mode(this@PcScreenActivity, option)
                    },
                    keyboard = { keyboard(true) },
                    frame = { zoom ->
                        viewer?.frame(zoom)
                        menu = false
                    },
                    display = { id ->
                        if (state.together) layout?.regions?.getOrNull(state.displays.indexOfFirst { it.id == id })?.let { viewer?.focus(it) }
                        else if (state.displays.singleOrNull()?.id != id) switchDisplays(listOf(id))
                        if (state.together || state.displays.singleOrNull()?.id == id) menu = false
                    },
                    showDisplay = { id, show ->
                        screen.hide(id, !show)
                        switchDisplays(state.displays.map { it.id }.let { if (show) it + id else it - id })
                    },
                    allDisplays = {
                        viewer?.focus(PC_WHOLE_PICTURE)
                        menu = false
                    },
                    sound = { screen.setSound(this@PcScreenActivity, it) },
                    quality = { if (screen.changeQuality(this@PcScreenActivity, it)) switchDisplays(wanted) },
                    sas = {
                        screen.sas(this@PcScreenActivity)
                        menu = false
                    },
                    disconnect = { finish() },
                ),
            )
        }
    }
}
