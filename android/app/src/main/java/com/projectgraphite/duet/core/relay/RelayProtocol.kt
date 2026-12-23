package com.projectgraphite.duet.core.relay

import kotlinx.serialization.Serializable

private val HOST = Regex("[a-z0-9]([a-z0-9.-]*[a-z0-9])?(:[0-9]{1,5})?")
private val DEVICE = Regex("[0-9a-f]{64}")

@Serializable
internal data class RelayPeer(val host: String, val device: String) {
    val valid get() = HOST.matches(host) && port in 1..65535 && DEVICE.matches(device)
    val name get() = host.substringBefore(':')
    val port get() = host.substringAfter(':', "443").toInt()
    val local get() = name == "127.0.0.1"
}

@Serializable
internal data class RelayKeyOffer(val key: String, val t: String = "relayKey")

@Serializable
internal data class RelayChallenge(val v: Int, val nonce: String)

@Serializable
internal data class RelayCall(val device: String, val to: String, val proof: String, val t: String = "call")

@Serializable
internal data class RelayRefusal(val reason: String)
