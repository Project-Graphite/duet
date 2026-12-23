package com.projectgraphite.duet.core.link

import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.asExecutor
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withTimeoutOrNull
import android.net.Network
import java.io.IOException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.security.SecureRandom
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit
import javax.net.SocketFactory

internal class AwayBridge {
    class Pipe(val pcId: String, val type: String? = null, val control: Session? = null, val network: Network? = null) {
        @Volatile var established = false

        fun matches(type: String, pcId: String, active: Session?) =
            control != null && control === active && this.type == type && this.pcId == pcId
    }

    private val ports = ConcurrentHashMap<Int, Pipe>()
    private val random = SecureRandom()
    private val dns = Dispatchers.IO.asExecutor()

    fun pipe(port: Int): Pipe? = ports[port]

    suspend fun bridge(
        sockets: SocketFactory, resolve: (String) -> Array<InetAddress>,
        endpoints: List<AwayEndpoint>, tokenHash: String, port: Int, pipe: Pipe, pipeId: String? = null,
    ): Boolean = coroutineScope {
        val deadline = if (pipeId == null) Long.MAX_VALUE else System.nanoTime() + TimeUnit.SECONDS.toNanos(30)
        for ((index, endpoint) in endpoints.withIndex()) {
            ensureActive()
            val now = System.nanoTime()
            val endpointDeadline = now + if (pipeId == null) TimeUnit.SECONDS.toNanos(5)
            else minOf(TimeUnit.SECONDS.toNanos(5), (deadline - now) / (endpoints.size - index))
            if (millisLeft(endpointDeadline) <= 0) break
            val addresses = try {
                withTimeoutOrNull(millisLeft(endpointDeadline).toLong()) {
                    suspendCancellableCoroutine<Array<InetAddress>> { destination ->
                        dns.execute {
                            if (destination.isActive) destination.resumeWith(runCatching { resolve(endpoint.host) })
                        }
                    }
                } ?: continue
            } catch (unreachable: IOException) {
                continue
            }
            for (address in addresses) {
                if (millisLeft(endpointDeadline) <= 0) break
                try {
                    if (connect(sockets, InetSocketAddress(address, endpoint.port), endpointDeadline, tokenHash, port, pipe, pipeId)) {
                        return@coroutineScope true
                    }
                } catch (unreachable: IOException) {
                    ensureActive()
                }
            }
        }
        false
    }

    private suspend fun connect(
        sockets: SocketFactory, address: InetSocketAddress, deadline: Long, tokenHash: String, port: Int, pipe: Pipe, pipeId: String?,
    ): Boolean = coroutineScope {
        sockets.createSocket().use { remote ->
            Socket().use { local ->
                val closer = launch(start = CoroutineStart.UNDISPATCHED) {
                    try {
                        awaitCancellation()
                    } finally {
                        try {
                            remote.close()
                        } finally {
                            local.close()
                        }
                    }
                }
                try {
                    remote.tcpNoDelay = true
                    remote.connect(address, millisLeft(deadline).takeIf { it > 0 } ?: return@coroutineScope false)
                    remote.soTimeout = millisLeft(deadline).takeIf { it > 0 } ?: return@coroutineScope false
                    val input = remote.getInputStream()
                    val output = remote.getOutputStream()
                    output.write(awayPreface(tokenHash, pipeId, ByteArray(32).also(random::nextBytes), System.currentTimeMillis() / 1000, ByteArray(16).also(random::nextBytes)))
                    if (input.read() != 1) return@coroutineScope false
                    ensureActive()
                    remote.soTimeout = 0
                    val loopback = InetAddress.getByName("127.0.0.1")
                    local.bind(InetSocketAddress(loopback, 0))
                    val localPort = local.localPort
                    ports[localPort] = pipe
                    try {
                        local.connect(InetSocketAddress(loopback, port))
                        splice(input, output, local.getInputStream(), local.getOutputStream(), 0)
                    } catch (closed: IOException) {
                        ensureActive()
                    } finally {
                        ports.remove(localPort, pipe)
                    }
                    pipeId != null || pipe.established
                } finally {
                    closer.cancel()
                }
            }
        }
    }

    private fun millisLeft(deadline: Long) = TimeUnit.NANOSECONDS.toMillis(deadline - System.nanoTime()).toInt()
}
