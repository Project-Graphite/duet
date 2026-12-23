package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.MAX_LINE_BYTES
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream

fun InputStream.readLineUtf8(): String? {
    var buffer = ByteArray(256)
    var size = 0
    while (true) {
        val next = read()
        if (next == -1) return if (size == 0) null else String(buffer, 0, size, Charsets.UTF_8)
        if (next == '\n'.code) return String(buffer, 0, size, Charsets.UTF_8)
        if (size >= MAX_LINE_BYTES) throw IOException("Line longer than $MAX_LINE_BYTES bytes")
        if (size == buffer.size) buffer = buffer.copyOf(size * 2)
        buffer[size++] = next.toByte()
    }
}

fun fitsOnOneLine(line: String) = line.toByteArray(Charsets.UTF_8).size < MAX_LINE_BYTES

fun Throwable.summary() = "${javaClass.simpleName}: $message"

inline fun <reified T> OutputStream.writeMessage(message: T) {
    write((DuetJson.encodeToString(message) + "\n").toByteArray(Charsets.UTF_8))
    flush()
}

fun InputStream.skipExactly(size: Long) {
    var remaining = size
    while (remaining > 0) {
        val skipped = skip(remaining)
        if (skipped == 0L && read() == -1) throw IOException("The source ended with $remaining bytes left to skip")
        remaining -= maxOf(skipped, 1)
    }
}

fun copyExactly(input: InputStream, output: OutputStream, size: Long) {
    val buffer = ByteArray(64 * 1024)
    var remaining = size
    while (remaining > 0) {
        val read = input.read(buffer, 0, minOf(buffer.size.toLong(), remaining).toInt())
        if (read == -1) throw IOException("Connection closed with $remaining bytes left")
        output.write(buffer, 0, read)
        remaining -= read
    }
}
