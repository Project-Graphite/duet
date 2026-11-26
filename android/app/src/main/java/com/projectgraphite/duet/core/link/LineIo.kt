package com.projectgraphite.duet.core.link

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.MAX_LINE_BYTES
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream

fun InputStream.readLineUtf8(): String? {
    val buffer = ByteArrayOutputStream()
    while (true) {
        val next = read()
        if (next == -1) return if (buffer.size() == 0) null else buffer.toString(Charsets.UTF_8.name())
        if (next == '\n'.code) return buffer.toString(Charsets.UTF_8.name())
        if (buffer.size() >= MAX_LINE_BYTES) throw IOException("Line longer than $MAX_LINE_BYTES bytes")
        buffer.write(next)
    }
}

fun fitsOnOneLine(line: String) = line.toByteArray(Charsets.UTF_8).size < MAX_LINE_BYTES

fun Throwable.summary() = "${javaClass.simpleName}: $message"

inline fun <reified T> OutputStream.writeMessage(message: T) {
    write((DuetJson.encodeToString(message) + "\n").toByteArray(Charsets.UTF_8))
    flush()
}
