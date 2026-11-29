package com.projectgraphite.duet.core.link

import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException
import java.net.URI
import java.net.URISyntaxException
import java.net.UnknownHostException
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import java.util.Locale
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory

internal const val STREAM_READY_MILLIS = 30_000

internal fun relayAddress(value: String, debug: Boolean): URI? {
    val uri = try {
        URI(value)
    } catch (invalid: URISyntaxException) {
        return null
    }
    val host = uri.host?.lowercase(Locale.ROOT) ?: return null
    if (uri.rawUserInfo != null || uri.rawQuery != null || uri.rawFragment != null ||
        (uri.port != -1 && uri.port !in 1..65535)) return null
    return when (uri.scheme?.lowercase(Locale.ROOT)) {
        "wss" -> uri
        "ws" -> uri.takeIf {
            host == "localhost" || isLoopbackLiteral(host) ||
                (debug && host == "10.0.2.2")
        }
        else -> null
    }
}

private fun isLoopbackLiteral(host: String): Boolean {
    if (!host.startsWith("[") && !(host.startsWith("127.") && host.all { it in '0'..'9' || it == '.' })) return false
    return try {
        InetAddress.getByName(host).isLoopbackAddress
    } catch (invalid: UnknownHostException) {
        false
    }
}

internal class RelayWebSocket(raw: Socket, address: URI, room: String) {
    private val random = SecureRandom()
    private val socket: Socket
    private val source: DataInputStream
    private val sink: OutputStream
    private var fragmentedBinary = false
    private var closed = false
    private var deadline: Long? = null

    init {
        require(RELAY_ROOM.matches(room))
        val secure = address.scheme.equals("wss", ignoreCase = true)
        val port = if (address.port != -1) address.port else if (secure) 443 else 80
        val host = address.host.removeSurrounding("[", "]")
        val endpoint = InetSocketAddress(host, port)
        if (!secure && host != "10.0.2.2" && endpoint.address?.isLoopbackAddress != true)
            throw IOException("Relay requires TLS")
        raw.connect(endpoint, CONNECT_TIMEOUT)
        raw.soTimeout = CONNECT_TIMEOUT
        socket = if (secure) {
            val factory = SSLSocketFactory.getDefault() as SSLSocketFactory
            (factory.createSocket(raw, host, port, true) as SSLSocket).apply {
                sslParameters = sslParameters.apply { endpointIdentificationAlgorithm = "HTTPS" }
                startHandshake()
            }
        } else raw
        source = DataInputStream(BufferedInputStream(socket.getInputStream()))
        sink = BufferedOutputStream(socket.getOutputStream())
        upgrade(address, room)
    }

    fun awaitReady(timeoutMillis: Int = READY_TIMEOUT) {
        deadline = System.nanoTime() + timeoutMillis * 1_000_000L
        val ready = ByteArrayOutputStream()
        var opcode = 1
        try {
            while (true) {
                val frame = receive() ?: throw IOException("Relay closed before ready")
                if (frame.opcode != opcode || ready.size() + frame.payload.size > READY.length || (frame.payload.isEmpty() && !frame.final))
                    throw IOException("Invalid relay ready message")
                ready.write(frame.payload)
                if (frame.final) {
                    if (ready.toString("US-ASCII") != READY) throw IOException("Invalid relay ready message")
                    deadline = null
                    socket.soTimeout = PIPE_TIMEOUT
                    return
                }
                opcode = 0
            }
        } catch (failed: IOException) {
            socket.close()
            throw failed
        }
    }

    val input: InputStream = object : InputStream() {
        private var payload = ByteArray(0)
        private var offset = 0

        override fun read(): Int {
            if (!refill()) return -1
            return payload[offset++].toInt() and 0xff
        }

        override fun read(bytes: ByteArray, start: Int, length: Int): Int {
            require(start >= 0 && length >= 0 && start <= bytes.size - length)
            if (length == 0) return 0
            if (!refill()) return -1
            val count = minOf(length, payload.size - offset)
            payload.copyInto(bytes, start, offset, offset + count)
            offset += count
            return count
        }

        private fun refill(): Boolean {
            while (offset == payload.size) {
                val frame = receive() ?: return false
                if (frame.opcode != (if (fragmentedBinary) 0 else 2)) throw IOException("Invalid relay binary frame")
                fragmentedBinary = !frame.final
                payload = frame.payload
                offset = 0
            }
            return true
        }

        override fun close() = closeSocket()
    }

    val output: OutputStream = object : OutputStream() {
        override fun write(value: Int) = send(2, byteArrayOf(value.toByte()), 0, 1)

        override fun write(bytes: ByteArray, offset: Int, length: Int) {
            require(offset >= 0 && length >= 0 && offset <= bytes.size - length)
            var sent = 0
            while (sent < length) {
                val count = minOf(length - sent, MAX_WRITE)
                send(2, bytes, offset + sent, count)
                sent += count
            }
        }

        override fun close() = closeSocket()
    }

    private fun upgrade(address: URI, room: String) {
        val key = Base64.getEncoder().encodeToString(ByteArray(16).also(random::nextBytes))
        val target = address.rawPath.orEmpty().trimEnd('/') + "/v1/room/$room?role=phone"
        val request = "GET $target HTTP/1.1\r\nHost: ${address.rawAuthority}\r\nUpgrade: websocket\r\n" +
            "Connection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: $key\r\n\r\n"
        sink.write(request.toByteArray(Charsets.US_ASCII))
        sink.flush()

        if (httpLine().split(' ', limit = 3).take(2) != listOf("HTTP/1.1", "101"))
            throw IOException("Relay refused WebSocket upgrade")
        val headers = mutableMapOf<String, String>()
        repeat(64) {
            val line = httpLine()
            if (line.isEmpty()) {
                val accept = Base64.getEncoder().encodeToString(
                    MessageDigest.getInstance("SHA-1").digest((key + ACCEPT_GUID).toByteArray(Charsets.US_ASCII)),
                )
                if (headers["upgrade"]?.equals("websocket", ignoreCase = true) != true ||
                    headers["connection"]?.split(',')?.any { it.trim().equals("upgrade", ignoreCase = true) } != true ||
                    headers["sec-websocket-accept"] != accept || "sec-websocket-extensions" in headers ||
                    "sec-websocket-protocol" in headers) throw IOException("Invalid relay WebSocket upgrade")
                return
            }
            val separator = line.indexOf(':')
            if (separator <= 0) throw IOException("Invalid relay response header")
            val name = line.substring(0, separator).lowercase(Locale.ROOT)
            headers.merge(name, line.substring(separator + 1).trim()) { first, next -> "$first,$next" }
        }
        throw IOException("Too many relay response headers")
    }

    private fun httpLine(): String {
        val line = ByteArrayOutputStream()
        repeat(8192) {
            val byte = source.readUnsignedByte()
            if (byte == 13 && source.readUnsignedByte() == 10) return line.toString("US-ASCII")
            if (byte !in 32..126 && byte != 9) throw IOException("Invalid relay response line")
            line.write(byte)
        }
        throw IOException("Relay response line is too long")
    }

    private fun receive(): Frame? {
        while (true) {
            deadline?.let {
                val left = (it - System.nanoTime()) / 1_000_000
                if (left <= 0) throw SocketTimeoutException("Relay did not become ready in time")
                socket.soTimeout = left.coerceAtMost(Int.MAX_VALUE.toLong()).toInt()
            }
            val first = source.read()
            if (first == -1) return null
            val second = source.readUnsignedByte()
            val opcode = first and 15
            val final = first and 0x80 != 0
            if (first and 0x70 != 0 || second and 0x80 != 0) throw IOException("Invalid relay frame flags")
            val size = when (val length = second and 0x7f) {
                126 -> source.readUnsignedShort().toLong().also { if (it < 126) throw IOException("Invalid relay frame length") }
                127 -> source.readLong().also { if (it < 65536) throw IOException("Invalid relay frame length") }
                else -> length.toLong()
            }
            if (size > MAX_FRAME || (opcode >= 8 && (!final || size > 125))) throw IOException("Invalid relay frame size")
            val payload = ByteArray(size.toInt()).also(source::readFully)
            when (opcode) {
                0, 1, 2 -> return Frame(opcode, final, payload)
                8 -> {
                    if (payload.size == 1) throw IOException("Invalid relay close frame")
                    runCatching { send(8, payload, 0, payload.size) }
                    return null
                }
                9 -> send(10, payload, 0, payload.size)
                10 -> Unit
                else -> throw IOException("Invalid relay frame opcode")
            }
        }
    }

    @Synchronized
    private fun send(opcode: Int, bytes: ByteArray, offset: Int, length: Int) {
        if (closed) throw IOException("Relay socket closed")
        if (opcode == 8) closed = true
        sink.write(0x80 or opcode)
        if (length < 126) {
            sink.write(0x80 or length)
        } else {
            sink.write(0x80 or 126)
            sink.write(length shr 8)
            sink.write(length and 0xff)
        }
        val mask = ByteArray(4).also(random::nextBytes)
        sink.write(mask)
        sink.write(ByteArray(length) { (bytes[offset + it].toInt() xor mask[it % mask.size].toInt()).toByte() })
        sink.flush()
    }

    private fun closeSocket() {
        runCatching { send(8, byteArrayOf(0x03, 0xe8.toByte()), 0, 2) }
        socket.close()
    }

    private class Frame(val opcode: Int, val final: Boolean, val payload: ByteArray)

    private companion object {
        const val ACCEPT_GUID = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"
        const val READY = "{\"ready\":true}"
        const val MAX_WRITE = 32 * 1024
        const val MAX_FRAME = 64 * 1024
        const val CONNECT_TIMEOUT = 15_000
        const val READY_TIMEOUT = 615_000
        const val PIPE_TIMEOUT = 150_000
    }
}
