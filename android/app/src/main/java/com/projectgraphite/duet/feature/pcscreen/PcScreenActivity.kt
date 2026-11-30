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
import android.view.Surface
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Surface as Panel
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.lifecycleScope
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.ui.design.DuetTheme
import com.projectgraphite.duet.ui.design.ActionRow
import com.projectgraphite.duet.ui.design.Appear
import com.projectgraphite.duet.ui.design.IconAction
import com.projectgraphite.duet.ui.design.Reveal
import com.projectgraphite.duet.ui.design.SlideFromStart
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.StatusText
import com.projectgraphite.duet.ui.design.ToggleRow
import com.projectgraphite.duet.ui.design.TypeScale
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
    private var selected by mutableStateOf<String?>(null)
    private val modifiers = PcModifiers()
    private var modifierStates by mutableStateOf(modifiers.states)
    private var menu by mutableStateOf(false)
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
        probe = lifecycleScope.launch {
            try {
                val limits = withContext(Dispatchers.IO) { screen.limits(authorization.monitor) }
                localStatus = when {
                    target !== surface || !target.isValid -> pcScreenReason("unavailable")
                    limits == null -> pcScreenReason("unavailable")
                    restart -> screen.restart(this@PcScreenActivity, authorization, target, limits, mode)?.let(::pcScreenReason)
                    else -> screen.begin(this@PcScreenActivity, authorization, target, limits, mode)?.let(::pcScreenReason)
                }
                if (localStatus == null) selected = authorization.monitor.id
            } finally {
                probe = null
                authorizing = false
            }
        }
    }

    private val mode get() = if (screen.trackpad.state.value) PcInputMode.Trackpad else PcInputMode.Touch

    private fun switchDisplay(monitor: String?) {
        val authorization = screen.authorize(monitor) ?: return
        val target = surface?.takeIf { resumed && it.isValid } ?: return
        menu = false
        connect(authorization, target, restart = true)
    }

    @Suppress("DEPRECATION")
    private fun authenticate(monitor: String? = selected) {
        if (!resumed || surface?.isValid != true || authorizing) return
        val authorization = screen.authorize(monitor) ?: run {
            localStatus = pcScreenReason(if (monitor == null) "unavailable" else "monitor-lost")
            return
        }
        stopViewing()
        selected = authorization.monitor.id
        val keyguard = getSystemService(KeyguardManager::class.java)
        if (!keyguard.isDeviceSecure) {
            localStatus = "Set a screen lock on your phone to use PC screen."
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
        if (name !in MODIFIERS || name == "win" && modifierStates[name] == PcModifierState.Armed) return key(name)
        modifiers.tap(name)
        modifierStates = modifiers.states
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
        val selectedMode = if (trackpad) PcInputMode.Trackpad else PcInputMode.Touch
        val keyboardVisible = WindowInsets.ime.getBottom(LocalDensity.current) > 0
        SideEffect { imeVisible = keyboardVisible }
        BackHandler(enabled = menu) { menu = false }
        LaunchedEffect(state.requested, state.showing) {
            if (!state.showing) clearKeyboard()
            if (!state.requested) menu = false
            if (state.requested) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            else window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
        LaunchedEffect(keyboardVisible) {
            if (!keyboardVisible) releaseModifiers()
        }
        Column(Modifier.fillMaxSize().imePadding()) {
            Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
                AndroidView(
                    factory = { context ->
                        PcScreenSurface(context, ::surfaceChanged,
                            PcGestureSink { action, button, x, y, dx, dy -> screen.gesture(this@PcScreenActivity, action, button, x, y, dx, dy) },
                            ::keyboard, ::text, { key(it) }, ::physical).also { viewer = it }
                    },
                    modifier = Modifier.fillMaxSize(),
                    update = { it.display(state.video, state.showing, state.reconnecting, selectedMode, state.cursor) },
                )
                if (!state.showing) {
                    val line = when {
                        state.reconnecting -> "Reconnecting…"
                        state.advertisement?.enabled == false -> state.line
                        localStatus != null -> localStatus
                        authorizing -> "Confirm your identity."
                        state.line != null -> state.line
                        state.monitors.isEmpty() -> pcScreenReason("unavailable")
                        else -> null
                    }
                    Column(Modifier.safeDrawingPadding(), Arrangement.spacedBy(Space.s), Alignment.CenterHorizontally) {
                        line?.let {
                            Panel(color = Duet.colors.surface, shape = Shapes.medium) {
                                StatusText(it, TypeScale.body, Duet.colors.text, Modifier.padding(Space.m))
                            }
                        }
                        if (!state.requested) Row(horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                            DuetButton("Close", ButtonStyle.Quiet, true, compact = true) { finish() }
                            DuetButton("Start", ButtonStyle.Primary, surface != null && !authorizing && state.monitors.isNotEmpty(), compact = true) {
                                authenticate(selected?.takeIf { id -> state.monitors.any { it.id == id } })
                            }
                        }
                    }
                }
                if (state.requested) {
                    Appear(!menu, Modifier.align(Alignment.CenterStart)) {
                        IconAction(DuetIcons.chevron, "Open session menu", Modifier.graphicsLayer { rotationZ = -90f }, filled = true) { menu = true }
                    }
                }
                SlideFromStart(state.requested && menu, Modifier.align(Alignment.CenterStart).safeDrawingPadding()) { SessionMenu(state, selectedMode, Modifier) }
            }
            Reveal(state.showing && keyboardVisible) {
                Panel(color = Duet.colors.surface) {
                    Row(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal)).horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                        for ((label, name) in STRIP) {
                            val latch = modifierStates[name]
                            val style = when (latch) {
                                PcModifierState.Armed -> ButtonStyle.Secondary
                                PcModifierState.Locked -> ButtonStyle.Primary
                                null -> ButtonStyle.Quiet
                            }
                            DuetButton(label, style, true, Modifier.semantics {
                                if (name in MODIFIERS) stateDescription = when (latch) {
                                    PcModifierState.Armed -> "Armed"
                                    PcModifierState.Locked -> "Locked"
                                    null -> "Off"
                                }
                            }, compact = true) { stripKey(name) }
                        }
                        if (state.elevated) DuetButton("Ctrl+Alt+Del", ButtonStyle.Quiet, true, compact = true) {
                            screen.sas(this@PcScreenActivity)
                        }
                    }
                }
            }
        }
    }

    @Composable
    private fun SessionMenu(state: PcScreenStatus, mode: PcInputMode, modifier: Modifier) {
        var display by remember { mutableStateOf(false) }
        var quality by remember { mutableStateOf(false) }
        val settings by screen.settingValues.collectAsState()
        val qualityChoices = screen.qualityChoices
        Panel(modifier.widthIn(max = 300.dp), color = Duet.colors.surface, shape = Shapes.large) {
            Column(Modifier.verticalScroll(rememberScrollState()).padding(Space.m)) {
                Text("Input mode", style = TypeScale.label, color = Duet.colors.textMuted)
                Row(horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                    for (option in PcInputMode.entries) {
                        DuetButton(option.label, if (mode == option) ButtonStyle.Primary else ButtonStyle.Secondary, true, compact = true) {
                            screen.trackpad.set(option == PcInputMode.Trackpad)
                            screen.mode(this@PcScreenActivity, option)
                        }
                    }
                }
                ActionRow("Keyboard", enabled = state.showing) { keyboard(true) }
                if (state.monitors.size > 1) {
                    Box {
                        ActionRow("Display", enabled = probe == null) { display = true }
                        DropdownMenu(display, { display = false }) {
                            for (item in state.monitors) {
                                DropdownMenuItem(text = { Text(item.name) }, onClick = {
                                    display = false
                                    if (item.id != selected) switchDisplay(item.id)
                                })
                            }
                        }
                    }
                }
                ActionRow("Zoom to fit", enabled = state.video != null) { viewer?.zoomToFit(); menu = false }
                Box {
                    ActionRow("Quality", enabled = state.showing && probe == null) { quality = true }
                    DropdownMenu(quality, { quality = false }) {
                        for (choice in qualityChoices) {
                            val active = choice.value == settings["pcScreen.quality"]
                            DropdownMenuItem(text = { Text(choice.label) }, enabled = !active, onClick = {
                                quality = false
                                if (screen.changeQuality(this@PcScreenActivity, choice.value)) switchDisplay(selected)
                            })
                        }
                    }
                }
                val soundOn by screen.sound.state.collectAsState()
                ToggleRow(
                    title = "Sound",
                    detail = if (state.audioBlocked) PC_AUDIO_ECHO_NOTE else state.audioLine,
                    checked = pcSoundSwitchOn(soundOn, state.audioBlocked, state.audioActive, state.showing),
                    enabled = !state.audioBlocked,
                ) { screen.setSound(this@PcScreenActivity, it) }
                if (state.elevated) ActionRow("Ctrl+Alt+Del", enabled = state.showing) {
                    screen.sas(this@PcScreenActivity)
                    menu = false
                }
                ActionRow("Disconnect", danger = true) { finish() }
                if (state.away) Text(PC_SCREEN_AWAY_NOTE, style = TypeScale.small, color = Duet.colors.textMuted)
            }
        }
    }

    private companion object {
        val MODIFIERS = setOf("ctrl", "alt", "shift", "win")
        val STRIP = listOf(
            "Esc" to "escape", "Tab" to "tab", "Ctrl" to "ctrl", "Alt" to "alt", "Shift" to "shift", "Win" to "win",
            "←" to "left", "↑" to "up", "↓" to "down", "→" to "right", "Home" to "home", "End" to "end",
            "PgUp" to "pageup", "PgDn" to "pagedown", "Del" to "delete", "Ins" to "insert",
        ) + (1..12).map { "F$it" to "f$it" } + ("Print Screen" to "printscreen")
    }
}
