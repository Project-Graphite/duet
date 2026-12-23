package com.projectgraphite.duet.core.relay

import com.projectgraphite.duet.core.link.readLineUtf8
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonObject
import java.io.BufferedInputStream
import java.io.DataInputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.Socket
import java.nio.ByteBuffer
import java.security.MessageDigest
import java.util.Base64
import java.util.concurrent.ThreadLocalRandom
import javax.net.ssl.SSLSocket
import javax.net.ssl.SSLSocketFactory
import kotlin.experimental.xor

internal class RelayLine private constructor(val socket: Socket, private val peer: RelayPeer) {
    private val source = DataInputStream(BufferedInputStream(socket.getInputStream()))
    private val sink = socket.getOutputStream()
    private var left = 0L

    val input: InputStream = object : InputStream() {
        override fun read(): Int {
            val one = ByteArray(1)
            return if (read(one, 0, 1) == -1) -1 else one[0].toInt() and 0xff
        }

        override fun read(bytes: ByteArray, offset: Int, length: Int): Int {
            if (length == 0) return 0
            while (left == 0L) if (!nextFrame()) return -1
            return source.read(bytes, offset, minOf(length.toLong(), left).toInt()).also { if (it > 0) left -= it }
        }

        override fun close() = socket.close()
    }

    val output: OutputStream = object : OutputStream() {
        override fun write(byte: Int) = write(byteArrayOf(byte.toByte()), 0, 1)
        override fun write(bytes: ByteArray, offset: Int, length: Int) = writeFrame(BYTES, bytes, offset, length)
        override fun close() = socket.close()
    }

    fun call(key: RelayKey, waits: Boolean) = try {
        ask(key, waits)
    } catch (unreadable: SerializationException) {
        throw IOException("${peer.host} sent an unreadable message", unreadable)
    }

    private fun ask(key: RelayKey, waits: Boolean) {
        val (type, body) = hear()
        val challenge = if (type == "challenge") body.decode<RelayChallenge>() else null
        if (challenge?.v != 1) throw IOException("${peer.host} is not a Duet relay this version can use")
        val call = RelayCall(key.device, peer.device, key.prove(peer.host, challenge.nonce, "call", peer.device))
        DuetJson.encodeToString(call).toByteArray().let { writeFrame(TEXT, it, 0, it.size) }
        while (true) {
            val (answer, details) = hear()
            when (answer) {
                "joined" -> return
                "waiting" -> if (waits) socket.soTimeout = WAITING_SILENCE_MILLIS else throw IOException("The PC is not connected to ${peer.host}")
                else -> throw IOException("${peer.host} refused the call: " + if (answer == "refused") details.decode<RelayRefusal>().reason else answer)
            }
        }
    }

    private fun hear(): Pair<String, JsonObject> {
        if (!nextFrame()) throw EOFException("${peer.host} closed the connection")
        if (left > MAX_MESSAGE_BYTES) throw IOException("${peer.host} sent a message that is too long")
        val message = ByteArray(left.toInt()).also(source::readFully)
        left = 0
        return parseMessage(String(message, Charsets.UTF_8)) ?: throw IOException("${peer.host} sent an unreadable message")
    }

    private fun nextFrame(): Boolean {
        while (true) {
            val head = source.read()
            if (head == -1) return false
            val size = source.readUnsignedByte()
            val length = when (size) {
                126 -> source.readUnsignedShort().toLong()
                127 -> source.readLong()
                else -> size.toLong()
            }
            if (size > 127 || length < 0) throw IOException("${peer.host} sent a malformed frame")
            when (val opcode = head and 0x0f) {
                MORE, TEXT, BYTES -> {
                    left = length
                    return true
                }
                CLOSE -> return false
                else -> {
                    val payload = ByteArray(if (length <= 125) length.toInt() else throw IOException("${peer.host} sent a malformed frame")).also(source::readFully)
                    if (opcode == PING) writeFrame(PONG, payload, 0, payload.size)
                }
            }
        }
    }

    @Synchronized
    private fun writeFrame(opcode: Int, bytes: ByteArray, offset: Int, length: Int) {
        val mask = ByteArray(4).also(ThreadLocalRandom.current()::nextBytes)
        val frame = ByteBuffer.allocate(LONGEST_HEADER + length).put((0x80 or opcode).toByte())
        when {
            length < 126 -> frame.put((0x80 or length).toByte())
            length < 65_536 -> frame.put((0x80 or 126).toByte()).putShort(length.toShort())
            else -> frame.put((0x80 or 127).toByte()).putLong(length.toLong())
        }
        frame.put(mask)
        for (index in 0 until length) frame.put(bytes[offset + index] xor mask[index and 3])
        sink.write(frame.array(), 0, frame.position())
        sink.flush()
    }

    private fun shakeHands() {
        val key = Base64.getEncoder().encodeToString(ByteArray(16).also(ThreadLocalRandom.current()::nextBytes))
        sink.write("GET /duet HTTP/1.1\r\nHost: ${peer.host}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: $key\r\nSec-WebSocket-Version: 13\r\n\r\n".toByteArray())
        sink.flush()
        val status = source.readLineUtf8().orEmpty()
        val headers = generateSequence { source.readLineUtf8()?.trim()?.ifEmpty { null } }.take(MAX_HEADERS).associate { it.substringBefore(':').lowercase() to it.substringAfter(':').trim() }
        val expected = Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-1").digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").toByteArray()))
        if (!status.startsWith("HTTP/1.1 101 ") || headers["sec-websocket-accept"] != expected) throw IOException("${peer.host} did not open a relay line: ${status.trim().take(80)}")
    }

    companion object {
        private const val MORE = 0x0
        private const val TEXT = 0x1
        private const val BYTES = 0x2
        private const val CLOSE = 0x8
        private const val PING = 0x9
        private const val PONG = 0xa
        private const val LONGEST_HEADER = 14
        private const val MAX_MESSAGE_BYTES = 64 * 1024
        private const val MAX_HEADERS = 64
        private const val WAITING_SILENCE_MILLIS = 230_000

        fun open(plain: Socket, peer: RelayPeer): RelayLine {
            val socket = if (peer.local) plain else (SSLSocketFactory.getDefault().let { it as SSLSocketFactory }.createSocket(plain, peer.name, peer.port, true) as SSLSocket).apply {
                soTimeout = plain.soTimeout
                sslParameters = sslParameters.apply { endpointIdentificationAlgorithm = "HTTPS" }
                startHandshake()
            }
            return RelayLine(socket, peer).apply { shakeHands() }
        }
    }
}
