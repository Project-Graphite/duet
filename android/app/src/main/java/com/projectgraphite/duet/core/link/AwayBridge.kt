package com.projectgraphite.duet.core.link

import android.util.Log
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.relay.RelayKey
import com.projectgraphite.duet.core.relay.RelayLine
import com.projectgraphite.duet.core.relay.RelayPeer
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.asExecutor
import kotlinx.coroutines.async
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.selects.select
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withTimeoutOrNull
import android.net.Network
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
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
        @Volatile var relayed = false

        fun matches(type: String, pcId: String, active: Session?) =
            control != null && control === active && this.type == type && this.pcId == pcId
    }

    class Relay(val peer: RelayPeer, val waits: Boolean, val resolve: (String) -> Array<InetAddress>, val key: () -> RelayKey)

    private class Line(val socket: Socket, val input: InputStream, val output: OutputStream, val endpoint: AwayEndpoint? = null, val connection: Socket = socket)

    private val ports = ConcurrentHashMap<Int, Pipe>()
    private val random = SecureRandom()
    private val dns = Dispatchers.IO.asExecutor()

    fun pipe(port: Int): Pipe? = ports[port]

    suspend fun bridge(
        sockets: SocketFactory, resolve: (String) -> Array<InetAddress>,
        endpoints: List<AwayEndpoint>, tokenHash: String, port: Int, pipe: Pipe, pipeId: String? = null, relay: Relay? = null,
    ): Boolean = coroutineScope {
        val attempt = Attempt(sockets, resolve, tokenHash, pipeId)
        val closer = launch(start = CoroutineStart.UNDISPATCHED) {
            try {
                awaitCancellation()
            } finally {
                attempt.close()
            }
        }
        try {
            var direct = endpoints
            var relayed = relay
            while (true) {
                val line = attempt.reach(direct, relayed) ?: break
                pipe.relayed = line.endpoint == null
                carry(line, port, pipe)
                if (pipeId != null || pipe.established) return@coroutineScope true
                if (line.endpoint == null) relayed = null else direct = direct.drop(direct.indexOf(line.endpoint) + 1)
            }
            false
        } finally {
            closer.cancel()
        }
    }

    private suspend fun carry(line: Line, port: Int, pipe: Pipe) = line.socket.use {
        Socket().use { local ->
            line.socket.soTimeout = 0
            val loopback = InetAddress.getByName("127.0.0.1")
            local.bind(InetSocketAddress(loopback, 0))
            val localPort = local.localPort
            ports[localPort] = pipe
            try {
                local.connect(InetSocketAddress(loopback, port))
                splice(line.input, line.output, local.getInputStream(), local.getOutputStream(), 0)
            } catch (closed: IOException) {
                currentCoroutineContext().ensureActive()
            } finally {
                ports.remove(localPort, pipe)
            }
        }
    }

    private inner class Attempt(
        private val sockets: SocketFactory, private val resolve: (String) -> Array<InetAddress>, private val tokenHash: String, private val pipeId: String?,
    ) {
        private val deadline = if (pipeId == null) Long.MAX_VALUE else System.nanoTime() + TimeUnit.SECONDS.toNanos(30)
        private val opened = ConcurrentHashMap.newKeySet<Socket>()

        fun close(except: Socket? = null) = opened.filter { it !== except }.forEach(Socket::close)

        suspend fun reach(endpoints: List<AwayEndpoint>, relay: Relay?): Line? = coroutineScope {
            val direct = async { dial(endpoints) }
            val relayed = async {
                if (relay == null || withTimeoutOrNull(DIRECT_HEAD_START_MILLIS) { direct.await() } != null) null else call(relay)
            }
            val (first, other) = select {
                direct.onAwait { it to relayed }
                relayed.onAwait { it to direct }
            }
            (first ?: other.await())?.also {
                other.cancel()
                close(except = it.connection)
            }
        }

        private suspend fun dial(endpoints: List<AwayEndpoint>): Line? {
            for ((index, endpoint) in endpoints.withIndex()) {
                val now = System.nanoTime()
                val endpointDeadline = now + if (pipeId == null) TimeUnit.SECONDS.toNanos(5)
                else minOf(TimeUnit.SECONDS.toNanos(5), (deadline - now) / (endpoints.size - index))
                if (millisLeft(endpointDeadline) <= 0) break
                for (address in addresses(endpoint.host, resolve, endpointDeadline)) {
                    if (millisLeft(endpointDeadline) <= 0) break
                    try {
                        val socket = connect(InetSocketAddress(address, endpoint.port), endpointDeadline)
                        val line = Line(socket, socket.getInputStream(), socket.getOutputStream(), endpoint)
                        if (admitted(line, endpointDeadline)) return line
                        socket.close()
                    } catch (unreachable: IOException) {
                        currentCoroutineContext().ensureActive()
                    }
                }
            }
            return null
        }

        private suspend fun call(relay: Relay): Line? {
            val until = System.nanoTime() + TimeUnit.SECONDS.toNanos(10)
            val socket = addresses(relay.peer.name, relay.resolve, until).firstNotNullOfOrNull { address ->
                try {
                    connect(InetSocketAddress(address, relay.peer.port), until)
                } catch (unreachable: IOException) {
                    currentCoroutineContext().ensureActive()
                    null
                }
            } ?: return null
            return try {
                socket.soTimeout = RELAY_ANSWER_MILLIS
                val relayed = RelayLine.open(socket, relay.peer)
                relayed.call(relay.key(), relay.waits)
                val line = Line(relayed.socket, relayed.input, relayed.output, connection = socket)
                line.takeIf { admitted(it, System.nanoTime() + TimeUnit.MILLISECONDS.toNanos(RELAY_ANSWER_MILLIS.toLong())) }
            } catch (failed: IOException) {
                currentCoroutineContext().ensureActive()
                Log.i(LOG_TAG, "The relay did not connect the PC: ${failed.summary()}")
                null
            }
        }

        private suspend fun addresses(host: String, resolve: (String) -> Array<InetAddress>, deadline: Long): Array<InetAddress> = try {
            withTimeoutOrNull(millisLeft(deadline).toLong()) {
                suspendCancellableCoroutine<Array<InetAddress>> { destination ->
                    dns.execute {
                        if (destination.isActive) destination.resumeWith(runCatching { resolve(host) })
                    }
                }
            }
        } catch (unreachable: IOException) {
            null
        } ?: emptyArray()

        private suspend fun connect(address: InetSocketAddress, deadline: Long): Socket {
            val socket = sockets.createSocket()
            opened += socket
            if (!currentCoroutineContext().isActive) socket.close()
            socket.tcpNoDelay = true
            socket.connect(address, millisLeft(deadline).coerceAtLeast(1))
            return socket
        }

        private fun admitted(line: Line, deadline: Long): Boolean {
            line.socket.soTimeout = millisLeft(deadline).coerceAtLeast(1)
            line.output.write(awayPreface(tokenHash, pipeId, ByteArray(32).also(random::nextBytes), System.currentTimeMillis() / 1000, ByteArray(16).also(random::nextBytes)))
            return line.input.read() == 1
        }
    }

    private fun millisLeft(deadline: Long) = TimeUnit.NANOSECONDS.toMillis(deadline - System.nanoTime()).toInt()

    private companion object {
        const val DIRECT_HEAD_START_MILLIS = 700L
        const val RELAY_ANSWER_MILLIS = 15_000
    }
}
