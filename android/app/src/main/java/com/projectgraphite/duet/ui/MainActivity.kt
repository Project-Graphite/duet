package com.projectgraphite.duet.ui

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.ui.graphics.toArgb
import com.projectgraphite.duet.link
import com.projectgraphite.duet.link.LinkService

class MainActivity : ComponentActivity() {
    private val resumeCount = mutableIntStateOf(0)

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge(SystemBarStyle.dark(Graphite.Paper.toArgb()), SystemBarStyle.dark(Graphite.Paper.toArgb()))
        super.onCreate(savedInstanceState)
        if (link.preferences.stayAvailable.value) LinkService.start(this)
        setContent { DuetTheme { HomeScreen(link, resumeCount.intValue) } }
    }

    override fun onResume() {
        super.onResume()
        link.wirelessDebugging.refresh()
        resumeCount.intValue++
    }
}
