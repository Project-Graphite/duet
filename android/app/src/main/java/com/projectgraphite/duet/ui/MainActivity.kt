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
import androidx.lifecycle.lifecycleScope
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Locked
import com.projectgraphite.duet.link
import com.projectgraphite.duet.ui.design.DuetTheme
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

class MainActivity : ComponentActivity(), Locked {
    private val resumeCount = mutableIntStateOf(0)
    private val requested = mutableStateOf<String?>(null)
    private val reducedMotion = mutableStateOf(false)
    private var shortcut: String? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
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
        LinkService.showUi(this)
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
        shortcut?.let(::performOnceConnected) ?: link.focused(this)
        shortcut = null
    }

    override fun onStop() {
        super.onStop()
        LinkService.hideUi(this)
    }

    private fun performOnceConnected(action: String) {
        lifecycleScope.launch {
            withTimeoutOrNull(CONNECT_MILLIS) { link.status.first { it.state in setOf(LinkState.Connected, LinkState.NotPaired, LinkState.Disconnected) } }
            link.status.value.unavailable?.let { link.feedback(it.resolve(this@MainActivity)) } ?: link.perform(Intent(action))
        }
    }

    private fun take(intent: Intent) {
        intent.getStringExtra(DuetNotifications.PAGE)?.let { requested.value = it }
        if (intent.action in SHORTCUT_ACTIONS) shortcut = intent.action
    }

    private companion object {
        const val CONNECT_MILLIS = 10_000L
        val SHORTCUT_ACTIONS = setOf("com.projectgraphite.duet.START_SCREEN", "com.projectgraphite.duet.START_AUDIO", "com.projectgraphite.duet.SEND_CLIPBOARD")
    }
}
