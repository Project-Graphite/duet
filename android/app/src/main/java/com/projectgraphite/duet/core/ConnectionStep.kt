package com.projectgraphite.duet.core

import com.projectgraphite.duet.core.link.Link

enum class ConnectionStep { Connect, Disconnect, Unavailable }

fun connectionStep(state: LinkState) = when (state) {
    LinkState.Disconnected -> ConnectionStep.Connect
    LinkState.Connected, LinkState.Connecting, LinkState.Reconnecting, LinkState.Waiting -> ConnectionStep.Disconnect
    LinkState.NotPaired, LinkState.Pairing, LinkState.CouldNotConnect, LinkState.Stopped -> ConnectionStep.Unavailable
}

fun Link.toggleConnection() {
    when (connectionStep(status.value.state)) {
        ConnectionStep.Connect -> connect()
        ConnectionStep.Disconnect -> disconnect()
        ConnectionStep.Unavailable -> Unit
    }
}
