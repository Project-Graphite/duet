package com.projectgraphite.duet.core.relay

import com.projectgraphite.duet.core.link.readLineUtf8
import java.io.Closeable
import java.io.DataInputStream
import java.io.DataOutputStream
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.spec.ECGenParameterSpec
import java.util.Base64
import javax.net.ServerSocketFactory
import javax.net.ssl.SSLContext

internal class FakeRelay(certified: SSLContext? = null) : Closeable {
    val keys: KeyPair = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
    val key = RelayKey(keys.private, keys.public.encoded)
    val server: ServerSocket = (certified?.serverSocketFactory ?: ServerSocketFactory.getDefault()).createServerSocket(0, 4, InetAddress.getByName("127.0.0.1")).apply { soTimeout = 5_000 }
    val peer = RelayPeer("${if (certified == null) "127.0.0.1" else "localhost"}:${server.localPort}", "ab".repeat(32))

    fun answer() = Line(server.accept())

    override fun close() = server.close()

    class Line(private val socket: Socket) : Closeable {
        private val input = DataInputStream(socket.getInputStream())
        private val output = DataOutputStream(socket.getOutputStream())

        init {
            socket.soTimeout = 5_000
            val headers = generateSequence { input.readLineUtf8()?.trim()?.ifEmpty { null } }.toList()
            val key = headers.first { it.startsWith("Sec-WebSocket-Key: ") }.substringAfter(": ")
            val accept = Base64.getEncoder().encodeToString(MessageDigest.getInstance("SHA-1").digest((key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").toByteArray()))
            output.write("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: $accept\r\n\r\n".toByteArray())
        }

        fun send(opcode: Int, bytes: ByteArray) {
            output.writeByte(0x80 or opcode)
            when {
                bytes.size < 126 -> output.writeByte(bytes.size)
                bytes.size < 65_536 -> output.apply { writeByte(126) }.writeShort(bytes.size)
                else -> output.apply { writeByte(127) }.writeLong(bytes.size.toLong())
            }
            output.write(bytes)
        }

        fun tell(message: String) = send(1, message.toByteArray())

        fun next(): Pair<Int, ByteArray> {
            val opcode = input.readUnsignedByte() and 0x0f
            val size = input.readUnsignedByte()
            check(size and 0x80 != 0)
            val length = when (size and 0x7f) {
                126 -> input.readUnsignedShort()
                127 -> input.readLong().toInt()
                else -> size and 0x7f
            }
            val mask = ByteArray(4).also(input::readFully)
            return opcode to ByteArray(length).also(input::readFully).also { bytes -> bytes.indices.forEach { bytes[it] = (bytes[it].toInt() xor mask[it and 3].toInt()).toByte() } }
        }

        override fun close() = socket.close()
    }
}
