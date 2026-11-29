package com.projectgraphite.duet.core.link

import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.awaitCancellation
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.launch
import java.io.IOException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.URI
import java.util.concurrent.ConcurrentHashMap

internal class RelayBridge {
    data class Pipe(val pcId: String, val stream: String? = null, val control: Session? = null)

    private val ports = ConcurrentHashMap<Int, Pipe>()

    fun pipe(port: Int): Pipe? = ports[port]

    suspend fun bridge(address: URI, room: String, port: Int, pipe: Pipe) = coroutineScope {
        Socket().use { remote ->
            Socket().use { local ->
                val closer = launch(start = CoroutineStart.UNDISPATCHED) {
                    try {
                        awaitCancellation()
                    } finally {
                        remote.close()
                        local.close()
                    }
                }
                try {
                    val webSocket = RelayWebSocket(remote, address, room)
                    if (pipe.stream == null) webSocket.awaitReady() else webSocket.awaitReady(STREAM_READY_MILLIS)
                    ensureActive()
                    val loopback = InetAddress.getByName("127.0.0.1")
                    local.bind(InetSocketAddress(loopback, 0))
                    val localPort = local.localPort
                    ports[localPort] = pipe
                    try {
                        local.connect(InetSocketAddress(loopback, port))
                        splice(webSocket.input, webSocket.output, local.getInputStream(), local.getOutputStream(), 0)
                    } finally {
                        ports.remove(localPort, pipe)
                    }
                } catch (failed: IOException) {
                    ensureActive()
                    throw failed
                } finally {
                    closer.cancel()
                }
            }
        }
    }
}
