package com.projectgraphite.duet.core

import android.Manifest
import android.os.Build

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

    val detail: String? get() = reason.takeIf { state == LinkState.CouldNotConnect }

    val unavailable: String? get() = if (state == LinkState.Connected) null else listOfNotNull(label, detail).joinToString(": ")
}

enum class DisconnectedOn { Phone, Pc }

data class LinkFacts(
    val running: Boolean,
    val stayAvailable: Boolean,
    val paired: Boolean,
    val pairing: Boolean,
    val connecting: Boolean,
    val connected: Boolean,
    val overBluetooth: Boolean,
    val reconnecting: Boolean,
    val disconnectedOn: DisconnectedOn?,
    val localNetwork: Boolean,
    val bluetoothReady: Boolean,
    val nearbyAllowed: Boolean,
)

fun linkStatus(facts: LinkFacts): LinkStatus = when {
    facts.pairing -> LinkStatus(LinkState.Pairing)
    !facts.paired -> LinkStatus(LinkState.NotPaired)
    facts.connected -> LinkStatus(LinkState.Connected, if (facts.overBluetooth) "Bluetooth" else "Wi-Fi")
    facts.disconnectedOn == DisconnectedOn.Phone -> LinkStatus(LinkState.Disconnected, "on this phone")
    facts.disconnectedOn == DisconnectedOn.Pc -> LinkStatus(LinkState.Disconnected, "on the PC")
    !facts.running && !facts.stayAvailable -> LinkStatus(LinkState.Stopped)
    !facts.running -> LinkStatus(LinkState.CouldNotConnect, "Duet's service stopped")
    !facts.nearbyAllowed -> LinkStatus(LinkState.CouldNotConnect, "Nearby devices is off")
    !facts.localNetwork && !facts.bluetoothReady -> LinkStatus(LinkState.CouldNotConnect, "Wi-Fi is off")
    facts.connecting -> LinkStatus(LinkState.Connecting)
    facts.reconnecting -> LinkStatus(LinkState.Reconnecting)
    else -> LinkStatus(LinkState.Waiting)
}

val NEARBY_PERMISSIONS = buildList {
    if (Build.VERSION.SDK_INT >= 37) add("android.permission.ACCESS_LOCAL_NETWORK")
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) add(Manifest.permission.BLUETOOTH_CONNECT)
}
