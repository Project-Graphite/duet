package com.projectgraphite.duet.core.link

import android.net.Network
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.TrustStore
import com.projectgraphite.duet.core.relay.RelayKeys
import com.projectgraphite.duet.core.relay.RelayPeer
import kotlinx.coroutines.Job
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.isActive
import kotlinx.coroutines.joinAll
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.net.InetAddress
import java.util.concurrent.ConcurrentHashMap

private val AWAY_RETRY_MILLIS = listOf(5_000L, 15_000L, 30_000L, 60_000L, 300_000L)

internal fun awayRetryDelay(attempt: Int) = AWAY_RETRY_MILLIS[attempt.coerceAtMost(AWAY_RETRY_MILLIS.lastIndex)]

internal fun awayRetryDelay(attempt: Int, metered: Boolean) =
    if (metered && attempt >= AWAY_RETRY_MILLIS.lastIndex) 900_000L else awayRetryDelay(attempt)

internal fun Network.awayAddresses(host: String) = getAllByName(host).filter(InetAddress::awayDialable).toTypedArray()

internal class AwayDialer(
    private val trust: TrustStore, private val choices: AwayChoices, private val networks: LocalNetworks, private val permitted: StateFlow<Boolean>,
    private val refused: Flow<Boolean>, private val conversation: StateFlow<Conversation?>, private val session: StateFlow<Session?>,
) {
    private data class Target(val pc: PairedPc, val endpoints: List<AwayEndpoint>, val relay: RelayPeer?, val network: Network?, val onWifi: Boolean)

    private class Dial(val target: Target, val leaving: Job?) {
        lateinit var job: Job

        fun cancel(): List<Job> = listOfNotNull(job, leaving).onEach { it.cancel() }
    }

    private val bridge = AwayBridge()
    private val dials = ConcurrentHashMap<String, Dial>()
    private val nudges = MutableSharedFlow<Unit>(extraBufferCapacity = 1)

    fun pipe(port: Int) = bridge.pipe(port)

    fun nudge() = nudges.tryEmit(Unit)

    private fun relay(peer: RelayPeer, network: Network, waits: Boolean) = AwayBridge.Relay(peer, waits, network::getAllByName) { RelayKeys.of(peer) }

    suspend fun openPipe(active: Session, request: AwayPipe, port: Int): Boolean {
        val pc = trust.find(active.pcId) ?: return false
        val network = networks.defaultNetwork.value?.takeIf { permitted.value } ?: return false
        val choice = choices.of(pc.id)
        return bridge.bridge(
            network.socketFactory, network::awayAddresses, if (active.relayed) emptyList() else choice.dialEndpoints(), pc.tokenHash, port,
            AwayBridge.Pipe(pc.id, request.type, active), request.id, if (active.relayed) choice.dialRelay?.let { relay(it, network, waits = false) } else null,
        )
    }

    suspend fun watch(port: Int) = coroutineScope {
        val targets = combine(trust.pcs, choices.all, networks.defaultNetwork, networks.available, permitted) { pcs, choices, network, onWifi, permitted ->
            pcs.mapNotNull { pc -> choices[pc.id]?.takeIf { it.dials }?.let { Target(pc, it.dialEndpoints(), it.dialRelay, network.takeIf { permitted }, onWifi) } }
        }
        combine(targets, session, refused) { available, active, refused ->
            when (active?.route) {
                null -> available.filter { !refused && it.network != null && (it.endpoints.isNotEmpty() || it.relay != null) }
                RouteKind.Away -> available.filter { it.pc.id == active.pcId }
                else -> emptyList()
            } to active
        }.collect { (wanted, active) ->
            val byId = wanted.associateBy { it.pc.id }
            dials.filter { (id, dial) ->
                val next = byId[id]
                next == null || next.pc.tokenHash != dial.target.pc.tokenHash || active == null && next != dial.target
            }.flatMap { (id, dial) ->
                dials.remove(id)
                dial.cancel()
            }.joinAll()
            wanted.forEach { target ->
                val network = target.network ?: return@forEach
                val current = dials[target.pc.id]
                if (if (active == null) current != null else network == (current?.target?.network ?: active.network)) return@forEach
                val dial = Dial(target, current?.job)
                dials[target.pc.id] = dial
                dial.job = launch {
                    if (target.onWifi) delay(WIFI_HEAD_START_MILLIS)
                    var retry = 0
                    while (isActive && dials[target.pc.id] === dial) {
                        if (needed(network) && bridge.bridge(
                                network.socketFactory, network::awayAddresses, target.endpoints, target.pc.tokenHash, port, AwayBridge.Pipe(target.pc.id, network = network),
                                relay = target.relay?.let { relay(it, network, waits = networks.unmetered(network)) },
                            )
                        ) retry = 0
                        val nudged = withTimeoutOrNull(if (conversation.value != null) SWITCH_RETRY_MILLIS else awayRetryDelay(retry, !networks.unmetered(network))) { nudges.first() }
                        retry = if (nudged != null) 0 else (retry + 1).coerceAtMost(AWAY_RETRY_MILLIS.lastIndex)
                    }
                }
            }
        }
    }

    private fun needed(network: Network) = session.value.let { it == null || it.route == RouteKind.Away && it.network != network }

    private companion object {
        const val WIFI_HEAD_START_MILLIS = 3_000L
        const val SWITCH_RETRY_MILLIS = 1_000L
    }
}
