package com.projectgraphite.duet.ui

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.ui.graphics.toArgb
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.link

class MainActivity : ComponentActivity() {
    private val resumeCount = mutableIntStateOf(0)
    private val requested = mutableStateOf<String?>(null)
    private var shortcut: String? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge(SystemBarStyle.dark(Graphite.Paper.toArgb()), SystemBarStyle.dark(Graphite.Paper.toArgb()))
        super.onCreate(savedInstanceState)
        preferFastestRefresh()
        if (savedInstanceState == null) take(intent)
        setContent { DuetTheme { DuetUi(link, resumeCount.intValue, requested.value) { requested.value = null } } }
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
