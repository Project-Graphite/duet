package com.projectgraphite.duet.ui

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.provider.Settings
import androidx.activity.SystemBarStyle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.link
import com.projectgraphite.duet.ui.design.DuetTheme

class MainActivity : ComponentActivity() {
    private val resumeCount = mutableIntStateOf(0)
    private val requested = mutableStateOf<String?>(null)
    private val reducedMotion = mutableStateOf(false)
    private var shortcut: String? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        preferFastestRefresh()
        if (savedInstanceState == null) take(intent)
        setContent {
            val appearance by link.preferences.appearance.state.collectAsState()
            val dark = when (appearance) {
                Appearance.Dark -> true
                Appearance.Light -> false
                Appearance.System -> isSystemInDarkTheme()
            }
            LaunchedEffect(dark) {
                val bars = if (dark) SystemBarStyle.dark(Color.TRANSPARENT) else SystemBarStyle.light(Color.TRANSPARENT, Color.TRANSPARENT)
                enableEdgeToEdge(bars, bars)
            }
            DuetTheme(dark, reducedMotion.value) { DuetUi(link, resumeCount.intValue, requested.value) { requested.value = null } }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        take(intent)
    }

    override fun onStart() {
        super.onStart()
        LinkService.start(this)
    }

    override fun onResume() {
        super.onResume()
        link.refresh()
        reducedMotion.value = Settings.Global.getFloat(contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) == 0f
        resumeCount.intValue++
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (!hasFocus) return
        shortcut?.let { link.perform(Intent(it)) } ?: link.focused(this)
        shortcut = null
    }

    override fun onStop() {
        super.onStop()
        if (!isChangingConfigurations && !link.preferences.stayAvailable.state.value) LinkService.stop(this)
    }

    private fun take(intent: Intent) {
        intent.getStringExtra(DuetNotifications.PAGE)?.let { requested.value = it }
        if (intent.action in SHORTCUT_ACTIONS) shortcut = intent.action
    }

    @Suppress("DEPRECATION")
    private fun preferFastestRefresh() {
        val display = windowManager.defaultDisplay
        val current = display.mode
        val fastest = display.supportedModes
            .filter { it.physicalWidth == current.physicalWidth && it.physicalHeight == current.physicalHeight }
            .maxByOrNull { it.refreshRate } ?: return
        window.attributes = window.attributes.apply { preferredDisplayModeId = fastest.modeId }
    }

    private companion object {
        val SHORTCUT_ACTIONS = setOf("com.projectgraphite.duet.START_SCREEN", "com.projectgraphite.duet.START_AUDIO", "com.projectgraphite.duet.SEND_CLIPBOARD")
    }
}
