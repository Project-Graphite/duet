package com.projectgraphite.duet.feature.pcscreen

import android.app.KeyguardManager
import android.hardware.biometrics.BiometricManager
import android.hardware.biometrics.BiometricPrompt
import android.os.Build
import android.os.Bundle
import android.os.CancellationSignal
import android.view.KeyCharacterMap
import android.view.KeyEvent
import android.view.Surface
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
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
import com.projectgraphite.duet.ui.design.DuetTheme
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.StatusText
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
    private var modifiers by mutableStateOf(setOf<String>())
    private var pending: PcScreenAuthorization? = null
    private var authenticated: PcScreenAuthorization? = null
    private var biometric: CancellationSignal? = null
    private var probe: Job? = null
    private var deadKey = 0
    private var resumed = false
    private var autoStart = false
    private val credential = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        authResult(it.resultCode == RESULT_OK)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE or WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        autoStart = savedInstanceState == null
        setContent { DuetTheme(dark = true, reducedMotion = false) { Viewer() } }
    }

    override fun onStart() {
        super.onStart()
        LinkService.showUi(this)
    }

    override fun onResume() {
        super.onResume()
        resumed = true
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
        modifiers = emptySet()
        deadKey = 0
        viewer?.display(null, false)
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
        probe = lifecycleScope.launch {
            try {
                val limits = withContext(Dispatchers.IO) { screen.limits(authorization.monitor) }
                localStatus = when {
                    target !== surface || !target.isValid -> pcScreenReason("unavailable")
                    limits == null -> pcScreenReason("unavailable")
                    else -> screen.begin(this@PcScreenActivity, authorization, target, limits)?.let(::pcScreenReason)
                }
            } finally {
                probe = null
                authorizing = false
            }
        }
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
        if (granted) {
            authenticated = authorization
            continueWhenReady()
        } else {
            authorizing = false
            localStatus = pcScreenReason("declined")
            if (!lifecycle.currentState.isAtLeast(Lifecycle.State.STARTED)) LinkService.hideUi(this)
        }
    }

    private fun key(name: String, held: Set<String> = emptySet()) {
        screen.send(this, PcKey(name, (modifiers + held - name).toList()))
        modifiers = emptySet()
    }

    private fun text(value: String) {
        if (modifiers.isNotEmpty()) {
            pcTextKey(value)?.let { return key(it) }
        }
        pcTextInput(value, { screen.send(this, PcText(it)) }, { key(it) })
        modifiers = emptySet()
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean = physical(event) || super.dispatchKeyEvent(event)

    private fun physical(event: KeyEvent): Boolean {
        if (!resumed || !screen.state.value.showing || event.action == KeyEvent.ACTION_MULTIPLE) return false
        if (KeyEvent.isModifierKey(event.keyCode)) return true
        val held = buildSet {
            if (event.isCtrlPressed) add("ctrl")
            if (event.isAltPressed) add("alt")
            if (event.isShiftPressed) add("shift")
            if (event.isMetaPressed) add("win")
        }
        val name = pcKeyName(event.keyCode) ?: if (modifiers.isNotEmpty() || held.any { it != "shift" }) pcChordKey(event.keyCode) else null
        if (name != null) {
            if (event.action == KeyEvent.ACTION_DOWN) key(name, held)
            return true
        }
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
        val monitors = state.monitors
        val activeMonitor = monitors.firstOrNull { it.id == selected } ?: monitors.firstOrNull { it.primary } ?: monitors.firstOrNull()
        var chooser by remember { mutableStateOf(false) }
        var pan by remember { mutableStateOf(false) }
        LaunchedEffect(state.showing) {
            if (!state.showing) {
                pan = false
                viewer?.hideKeyboard()
            }
        }
        Column(Modifier.fillMaxSize().safeDrawingPadding().imePadding()) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                DuetButton("Close", ButtonStyle.Quiet, true, compact = true) { finish() }
                Row(Modifier.weight(1f).horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                    if (state.requested) {
                        DuetButton("Stop", ButtonStyle.Danger, true, compact = true) { stopViewing() }
                    } else {
                        DuetButton("Start", ButtonStyle.Primary, surface != null && !authorizing && activeMonitor != null, compact = true) {
                            authenticate(activeMonitor?.id)
                        }
                    }
                    if (monitors.size > 1) {
                        Box {
                            DuetButton(activeMonitor?.name.orEmpty(), ButtonStyle.Secondary, !authorizing, compact = true) { chooser = true }
                            DropdownMenu(expanded = chooser, onDismissRequest = { chooser = false }) {
                                monitors.forEach { monitor ->
                                    DropdownMenuItem(text = { Text(monitor.name) }, onClick = {
                                        chooser = false
                                        if (monitor.id != selected || !state.requested) authenticate(monitor.id)
                                    })
                                }
                            }
                        }
                    }
                    if (state.showing) {
                        DuetButton(if (pan) "Pan" else "Control", ButtonStyle.Secondary, true, compact = true) { pan = !pan }
                        DuetButton("Keyboard", ButtonStyle.Secondary, true, compact = true) { viewer?.showKeyboard() }
                    }
                }
            }
            if (state.away) Text(PC_SCREEN_AWAY_NOTE, style = TypeScale.small, color = Duet.colors.textMuted, modifier = Modifier.padding(horizontal = Space.s))
            Box(Modifier.weight(1f).fillMaxWidth(), contentAlignment = Alignment.Center) {
                AndroidView(
                    factory = { context ->
                        PcScreenSurface(context, ::surfaceChanged, { screen.send(this@PcScreenActivity, it) }, { screen.send(this@PcScreenActivity, it) }, ::text, { key(it) }, ::physical)
                            .also { viewer = it }
                    },
                    modifier = Modifier.fillMaxSize(),
                    update = { it.pan = pan; it.display(state.video, state.showing) },
                )
                if (!state.showing) {
                    val line = when {
                        state.advertisement?.enabled == false -> state.line
                        localStatus != null -> localStatus
                        authorizing -> "Confirm your identity."
                        state.line != null -> state.line
                        monitors.isEmpty() -> pcScreenReason("unavailable")
                        else -> null
                    }
                    line?.let { StatusText(it, TypeScale.body, Duet.colors.text, Modifier.padding(Space.l)) }
                }
            }
            if (state.showing) {
                Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(Space.xs)) {
                    for ((label, name) in STRIP) {
                        val style = if (name in modifiers) ButtonStyle.Primary else ButtonStyle.Quiet
                        DuetButton(label, style, true, compact = true) {
                            if (name !in MODIFIERS || modifiers == setOf(name)) key(name)
                            else modifiers = if (name in modifiers) modifiers - name else modifiers + name
                        }
                    }
                }
            }
        }
    }

    private companion object {
        val MODIFIERS = setOf("ctrl", "alt", "shift", "win")
        val STRIP = listOf(
            "Esc" to "escape", "Tab" to "tab", "Ctrl" to "ctrl", "Alt" to "alt", "Shift" to "shift", "Win" to "win",
            "←" to "left", "↑" to "up", "↓" to "down", "→" to "right", "Del" to "delete",
        )
    }
}
