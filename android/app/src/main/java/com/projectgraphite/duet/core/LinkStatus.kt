package com.projectgraphite.duet.core

import android.Manifest
import android.os.Build
import androidx.annotation.StringRes
import com.projectgraphite.duet.R

enum class LinkState(@StringRes val label: Int) {
    NotPaired(R.string.link_not_paired),
    Waiting(R.string.link_waiting),
    Connecting(R.string.link_connecting),
    Pairing(R.string.link_pairing),
    Connected(R.string.link_connected),
    Reconnecting(R.string.link_reconnecting),
    Disconnected(R.string.link_disconnected),
    CouldNotConnect(R.string.link_could_not_connect),
    Stopped(R.string.link_stopped),
}

enum class LinkReason(@StringRes val text: Int) {
    OnThisPhone(R.string.link_disconnected_on_phone),
    OnThePc(R.string.link_disconnected_on_pc),
    ServiceStopped(R.string.link_reason_service_stopped),
    NearbyOff(R.string.link_reason_nearby_off),
    WifiOff(R.string.link_reason_wifi_off),
}

data class LinkStatus(val state: LinkState, val route: RouteKind? = null, val reason: LinkReason? = null, val switching: Boolean = false, val saving: Boolean = false) {
    val label: UiText get() = when {
        switching -> UiText(R.string.link_switching)
        state == LinkState.Connected && route != null -> UiText(R.string.link_connected_route, listOf(UiText(route.label)))
        state == LinkState.Disconnected && reason != null -> UiText(reason.text)
        else -> UiText(state.label)
    }

    val away: Boolean get() = state == LinkState.Connected && route == RouteKind.Away

    val detail: UiText? get() = when {
        away -> UiText(if (saving) R.string.link_away_saving_detail else R.string.link_away_detail)
        state == LinkState.CouldNotConnect -> reason?.let { UiText(it.text) }
        else -> null
    }

    @get:StringRes val limits: Int? get() = when {
        !away -> null
        saving -> R.string.away_saving_note
        else -> R.string.away_capped_note
    }

    val unavailable: UiText? get() = if (state == LinkState.Connected) null else detail?.let { UiText(R.string.link_unavailable_reason, listOf(label, it)) } ?: label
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
    val switching: Boolean = false,
    val saving: Boolean = false,
)

fun linkStatus(facts: LinkFacts): LinkStatus = when {
    facts.pairing -> LinkStatus(LinkState.Pairing)
    !facts.paired -> LinkStatus(LinkState.NotPaired)
    facts.route != null -> LinkStatus(LinkState.Connected, facts.route, switching = facts.switching, saving = facts.saving && facts.route == RouteKind.Away)
    !facts.running && !facts.stayAvailable -> LinkStatus(LinkState.Stopped)
    facts.disconnectedOn == DisconnectedOn.Phone -> LinkStatus(LinkState.Disconnected, reason = LinkReason.OnThisPhone)
    facts.disconnectedOn == DisconnectedOn.Pc -> LinkStatus(LinkState.Disconnected, reason = LinkReason.OnThePc)
    !facts.running -> LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.ServiceStopped)
    !facts.nearbyAllowed && !facts.awayEnabled -> LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.NearbyOff)
    !facts.localNetwork && !facts.bluetoothReady && !facts.awayEnabled -> LinkStatus(LinkState.CouldNotConnect, reason = LinkReason.WifiOff)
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
