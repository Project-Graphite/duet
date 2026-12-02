package com.projectgraphite.duet.core

import android.Manifest
import android.os.Build

const val NEEDS_LOCAL = "Needs the same network"
const val AWAY_CAPPED_NOTE = "Away mode · Capped at 1280p, 30 fps · May use mobile data."

private const val AWAY_DETAIL = "Directly over the internet. May use mobile data."

enum class LinkState(val label: String) {
    NotPaired("Not paired"),
    Waiting("Waiting for your PC"),
    Connecting("Connecting…"),
    Pairing("Pairing…"),
    Connected("Connected"),
    Reconnecting("Reconnecting…"),
    Disconnected("Disconnected"),
    CouldNotConnect("Couldn't connect"),
    Stopped("Stopped"),
}

data class LinkStatus(val state: LinkState, val reason: String? = null) {
    val label: String get() = when (state) {
        LinkState.Connected, LinkState.Disconnected -> listOfNotNull(state.label, reason).joinToString(if (state == LinkState.Connected) " · " else " ")
        else -> state.label
    }

    val away: Boolean get() = state == LinkState.Connected && reason == RouteKind.Away.label

    val detail: String? get() = when {
        away -> AWAY_DETAIL
        state == LinkState.CouldNotConnect -> reason
        else -> null
    }

    val unavailable: String? get() = if (state == LinkState.Connected) null else listOfNotNull(label, detail).joinToString(": ")
}

enum class DisconnectedOn { Phone, Pc }

data class LinkFacts(
    val running: Boolean,
    val stayAvailable: Boolean,
    val paired: Boolean,
    val pairing: Boolean,
    val connecting: Boolean,
    val route: RouteKind?,
    val reconnecting: Boolean,
    val disconnectedOn: DisconnectedOn?,
    val localNetwork: Boolean,
    val bluetoothReady: Boolean,
    val nearbyAllowed: Boolean,
    val awayEnabled: Boolean = false,
)

fun linkStatus(facts: LinkFacts): LinkStatus = when {
    facts.pairing -> LinkStatus(LinkState.Pairing)
    !facts.paired -> LinkStatus(LinkState.NotPaired)
    facts.route != null -> LinkStatus(LinkState.Connected, facts.route.label)
    facts.disconnectedOn == DisconnectedOn.Phone -> LinkStatus(LinkState.Disconnected, "on this phone")
    facts.disconnectedOn == DisconnectedOn.Pc -> LinkStatus(LinkState.Disconnected, "on the PC")
    !facts.running && !facts.stayAvailable -> LinkStatus(LinkState.Stopped)
    !facts.running -> LinkStatus(LinkState.CouldNotConnect, "Duet's service stopped")
    !facts.nearbyAllowed && !facts.awayEnabled -> LinkStatus(LinkState.CouldNotConnect, "Nearby devices is off")
    !facts.localNetwork && !facts.bluetoothReady && !facts.awayEnabled -> LinkStatus(LinkState.CouldNotConnect, "Wi-Fi is off")
    facts.connecting -> LinkStatus(LinkState.Connecting)
    facts.reconnecting -> LinkStatus(LinkState.Reconnecting)
    else -> LinkStatus(LinkState.Waiting)
}

val NEARBY_PERMISSIONS = buildList {
    if (Build.VERSION.SDK_INT >= 37) add("android.permission.ACCESS_LOCAL_NETWORK")
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) add(Manifest.permission.BLUETOOTH_CONNECT)
}

fun pcAppAtLeast(pcApp: String?, major: Int, minor: Int): Boolean {
    val parts = pcApp?.split('.')?.takeIf { it.size == 3 }?.map { it.toIntOrNull() ?: return true } ?: return true
    return parts.all { it == 0 } || parts[0] > major || parts[0] == major && parts[1] >= minor
}
