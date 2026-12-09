package com.projectgraphite.duet.core

import org.junit.Assert.assertEquals
import org.junit.Test

class ConnectionStepTest {
    @Test
    fun aDisconnectedPcCanBeConnectedAndALiveOneDisconnected() {
        assertEquals(ConnectionStep.Connect, connectionStep(LinkState.Disconnected))
        listOf(LinkState.Connected, LinkState.Connecting, LinkState.Reconnecting, LinkState.Waiting).forEach {
            assertEquals(it.name, ConnectionStep.Disconnect, connectionStep(it))
        }
    }

    @Test
    fun nothingCanBeToggledBeforePairingOrWhileTheServiceIsDown() {
        listOf(LinkState.NotPaired, LinkState.Pairing, LinkState.CouldNotConnect, LinkState.Stopped).forEach {
            assertEquals(it.name, ConnectionStep.Unavailable, connectionStep(it))
        }
    }
}
