package com.projectgraphite.duet.core

import com.projectgraphite.duet.core.link.copyExactly
import com.projectgraphite.duet.core.link.skipExactly
import com.projectgraphite.duet.core.link.writeMessage
import kotlinx.serialization.Serializable
import java.io.InputStream

@Serializable
data class BytesHeader(val size: Long, val mime: String)

@Serializable
data class BytesError(val error: String)

fun Connection.sendBytes(mime: String, size: Long, source: InputStream) {
    socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
    output.writeMessage(BytesHeader(size, mime))
    source.use {
        it.skipExactly(from)
        copyExactly(it, output, size - from)
    }
    output.flush()
}

fun Connection.refuse(error: String) = output.writeMessage(BytesError(error))

const val TRANSFER_TIMEOUT_MILLIS = 30_000