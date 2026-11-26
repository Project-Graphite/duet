package com.projectgraphite.duet.core.link

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.launch
import java.io.IOException
import java.io.OutputStream
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.SSLSocket

internal class Session(private val socket: SSLSocket, private val output: OutputStream, val pcId: String, scope: CoroutineScope) {
    private val outbox = Channel<String>(Channel.UNLIMITED)
    private val cause = AtomicReference<String?>(null)

    val endedBy: String? get() = cause.get()

    init {
        scope.launch {
            try {
                for (line in outbox) {
                    output.write((line + "\n").toByteArray(Charsets.UTF_8))
                    output.flush()
                }
            } catch (failed: IOException) {
                record("write error ${failed.summary()}")
            } finally {
                socket.close()
            }
        }
    }

    fun enqueue(line: String) {
        outbox.trySend(line)
    }

    fun record(cause: String) {
        this.cause.compareAndSet(null, cause)
    }

    fun finish() {
        outbox.close()
    }

    fun close(cause: String) {
        record(cause)
        outbox.close()
        socket.close()
    }
}
