package com.projectgraphite.duet.core

import com.projectgraphite.duet.R
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LinkStatusTest {
    private val waiting = LinkFacts(
        running = true, stayAvailable = true, paired = true, pairing = false, connecting = false, route = null,
        reconnecting = false, disconnectedOn = null, localNetwork = true, bluetoothReady = false, nearbyAllowed = true,
    )

    @Test
    fun connectedOnlyWithAnOpenSession() {
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting))
        assertEquals(UiText(R.string.link_connected_route, listOf(UiText(R.string.route_wifi))), linkStatus(waiting.copy(route = RouteKind.WiFi)).label)
        assertEquals(UiText(R.string.link_connected_route, listOf(UiText(R.string.route_bluetooth))), linkStatus(waiting.copy(route = RouteKind.Bluetooth)).label)
        assertEquals(LinkStatus(LinkState.Connecting), linkStatus(waiting.copy(connecting = true)))
        assertEquals(LinkStatus(LinkState.Reconnecting), linkStatus(waiting.copy(reconnecting = true)))
    }

    @Test
    fun awayShowsTheDirectLinkAndKeepsActionsAvailable() {
        val status = linkStatus(waiting.copy(route = RouteKind.Away, localNetwork = false, awayEnabled = true))
        assertEquals(UiText(R.string.link_connected_route, listOf(UiText(R.string.route_away))), status.label)
        assertEquals(UiText(R.string.link_away_detail), status.detail)
        assertEquals(null, status.unavailable)
        assertTrue(status.away)
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting.copy(localNetwork = false, nearbyAllowed = false, awayEnabled = true)))
    }

    @Test
    fun savingMobileDataShowsOnlyWhileAway() {
        val away = linkStatus(waiting.copy(route = RouteKind.Away, saving = true))
        assertEquals(UiText(R.string.link_away_saving_detail), away.detail)
        assertEquals(R.string.away_saving_note, away.limits)
        assertEquals(R.string.away_capped_note, linkStatus(waiting.copy(route = RouteKind.Away)).limits)
        assertEquals(LinkStatus(LinkState.Connected, RouteKind.WiFi), linkStatus(waiting.copy(route = RouteKind.WiFi, saving = true)))
        assertEquals(null, linkStatus(waiting.copy(route = RouteKind.WiFi, saving = true)).limits)
    }

    @Test
    fun switchingStaysConnectedUnderItsOwnWord() {
        val status = linkStatus(waiting.copy(route = RouteKind.WiFi, switching = true))
        assertEquals(LinkState.Connected, status.state)
        assertEquals(UiText(R.string.link_switching), status.label)
        assertEquals(null, status.unavailable)
    }

    @Test
    fun everyOtherStateHasItsOwnWordAndReason() {
        assertEquals(LinkStatus(LinkState.NotPaired), linkStatus(waiting.copy(paired = false)))
        assertEquals(LinkStatus(LinkState.Pairing), linkStatus(waiting.copy(paired = false, pairing = true)))
        assertEquals(UiText(R.string.link_disconnected_on_phone), linkStatus(waiting.copy(disconnectedOn = DisconnectedOn.Phone)).label)
        assertEquals(UiText(R.string.link_disconnected_on_pc), linkStatus(waiting.copy(disconnectedOn = DisconnectedOn.Pc)).label)
        assertEquals(LinkStatus(LinkState.Stopped), linkStatus(waiting.copy(running = false, stayAvailable = false)))
        assertEquals(LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.ServiceStopped), linkStatus(waiting.copy(running = false)))
        assertEquals(LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.NearbyOff), linkStatus(waiting.copy(nearbyAllowed = false)))
        assertEquals(LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.WifiOff), linkStatus(waiting.copy(localNetwork = false)))
        assertEquals(LinkStatus(LinkState.Waiting), linkStatus(waiting.copy(localNetwork = false, bluetoothReady = true)))
    }

    @Test
    fun aStoppedServiceCanBeStartedAgainAfterDisconnecting() {
        listOf(DisconnectedOn.Phone, DisconnectedOn.Pc).forEach {
            assertEquals(LinkStatus(LinkState.Stopped), linkStatus(waiting.copy(running = false, stayAvailable = false, disconnectedOn = it)))
        }
    }

    @Test
    fun statusLineNamesTheStateOnce() {
        listOf(
            waiting to UiText(R.string.link_waiting),
            waiting.copy(route = RouteKind.WiFi) to UiText(R.string.link_connected_route, listOf(UiText(R.string.route_wifi))),
            waiting.copy(route = RouteKind.Bluetooth) to UiText(R.string.link_connected_route, listOf(UiText(R.string.route_bluetooth))),
            waiting.copy(connecting = true) to UiText(R.string.link_connecting),
            waiting.copy(reconnecting = true) to UiText(R.string.link_reconnecting),
            waiting.copy(paired = false) to UiText(R.string.link_not_paired),
            waiting.copy(paired = false, pairing = true) to UiText(R.string.link_pairing),
            waiting.copy(disconnectedOn = DisconnectedOn.Phone) to UiText(R.string.link_disconnected_on_phone),
            waiting.copy(disconnectedOn = DisconnectedOn.Pc) to UiText(R.string.link_disconnected_on_pc),
            waiting.copy(running = false, stayAvailable = false) to UiText(R.string.link_stopped),
            waiting.copy(running = false) to UiText(R.string.link_could_not_connect),
            waiting.copy(nearbyAllowed = false) to UiText(R.string.link_could_not_connect),
            waiting.copy(localNetwork = false) to UiText(R.string.link_could_not_connect),
        ).forEach { (facts, line) -> assertEquals(line, linkStatus(facts).label) }
    }

    @Test
    fun actionsSayWhyTheyAreUnavailable() {
        assertEquals(null, LinkStatus(LinkState.Connected, RouteKind.WiFi).unavailable)
        assertEquals(UiText(R.string.link_waiting), LinkStatus(LinkState.Waiting).unavailable)
        assertEquals(UiText(R.string.link_unavailable_reason, listOf(UiText(R.string.link_could_not_connect), UiText(R.string.link_reason_wifi_off))), LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.WifiOff).unavailable)
    }
}
