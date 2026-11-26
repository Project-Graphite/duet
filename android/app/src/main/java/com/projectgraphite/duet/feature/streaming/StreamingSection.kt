package com.projectgraphite.duet.feature.streaming

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.ui.ButtonStyle
import com.projectgraphite.duet.ui.GraphiteButton

@Composable
fun StreamButtons(streaming: StreamingFeature, connected: Boolean) {
    val stream by streaming.stream.collectAsState()
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        GraphiteButton("Play audio", ButtonStyle.Primary, connected && stream.mode != "audio" && stream.mode != "connecting", Modifier.weight(1f)) { streaming.requestStream("audio") }
        GraphiteButton("Mirror screen", ButtonStyle.Secondary, connected && stream.mode != "screen" && stream.mode != "connecting", Modifier.weight(1f)) { streaming.requestStream("screen") }
    }
    if (stream.mode != "idle") {
        Spacer(Modifier.size(8.dp))
        GraphiteButton("Stop streaming", ButtonStyle.Secondary, true, Modifier.fillMaxWidth()) { streaming.requestStream("stop") }
    }
}

fun streamDescription(stream: StreamStatus, connected: Boolean) = when {
    stream.error == "needs-adb-pairing" -> "Your PC needs the wireless debugging pairing code. Follow Set up streaming on the PC."
    stream.error == "adb-unavailable" -> "Your PC couldn't reach this phone through wireless debugging."
    stream.error == "engine-failed" -> "Streaming stopped unexpectedly."
    stream.error == "needs-wifi" -> "Screen mirroring needs Wi-Fi or a USB cable."
    stream.error == "bluetooth-unavailable" -> "Your PC couldn't open Bluetooth audio. Check this phone is paired with it in Bluetooth settings."
    stream.mode == "audio" && stream.via == "bluetooth" -> "Playing this phone's audio on your PC over Bluetooth"
    stream.mode == "audio" -> "Playing this phone's audio on your PC"
    stream.mode == "screen" -> "Mirroring this screen to your PC"
    stream.mode == "connecting" -> "Connecting…"
    connected -> "Ready to stream"
    else -> null
}
