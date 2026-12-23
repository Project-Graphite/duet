package com.projectgraphite.duet.core.link

import android.net.Network
import android.util.Log
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.LOG_TAG

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.protocol.MAX_LINE_BYTES
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.IOException
import java.io.OutputStream
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.SSLSocket

internal interface SessionStreamFeature : Feature {
    fun sessionChanged(session: Conversation?, canResume: Boolean = true)
    fun receive(session: Conversation, type: String, body: JsonObject)
    fun stream(session: Conversation, type: String, body: JsonObject): suspend (Stream) -> Unit
    fun pipeWanted(session: Conversation, type: String): Boolean
}

internal fun frameOf(line: String): ByteArray? = "$line\n".toByteArray(Charsets.UTF_8).takeIf { bytes ->
    (bytes.size <= MAX_LINE_BYTES).also { fits ->
        if (!fits) Log.i(LOG_TAG, "Dropped a message of ${bytes.size - 1} bytes that does not fit on one line")
    }
}

internal class Session(
    private val socket: SSLSocket, private val output: OutputStream, val pcId: String, val route: RouteKind, scope: CoroutineScope, val network: Network? = null, val relayed: Boolean = false,
) {
    private val outbox = Channel<ByteArray>(Channel.UNLIMITED)
    private val cause = AtomicReference<String?>(null)

    private val pipesJob = Job(scope.coroutineContext[Job])
    private val pipes = CoroutineScope(scope.coroutineContext + pipesJob)

    private val pipeJobs = ConcurrentHashMap<String, Pair<String, Job>>()

    private val pipeDials = ArrayDeque<Long>()

    private fun pipeDialAllowed(now: Long) = synchronized(pipeDials) {
        while (pipeDials.isNotEmpty() && now - pipeDials.first() >= TimeUnit.MINUTES.toNanos(1)) pipeDials.removeFirst()
        (pipeDials.size < AWAY_MAX_PIPE_DIALS_PER_MINUTE).also { if (it) pipeDials.addLast(now) }
    }

    fun openPipe(id: String, type: String, now: Long = System.nanoTime(), bridge: suspend () -> Unit): Job? {
        val pipe = pipes.launch(start = CoroutineStart.LAZY) { bridge() }
        val opening = type to pipe
        if (pipeJobs.size >= AWAY_MAX_PIPES || !pipeDialAllowed(now) || pipeJobs.putIfAbsent(id, opening) != null) {
            pipe.cancel()
            return null
        }
        pipe.invokeOnCompletion { pipeJobs.remove(id, opening) }
        pipe.start()
        return pipe
    }

    fun cancelPipes(type: String) = pipeJobs.values.filter { it.first == type }.forEach { it.second.cancel() }

    val endedBy: String? get() = cause.get()

    var silenceMillis = 0
        set(value) {
            field = value
            if (!socket.isClosed) socket.soTimeout = value
        }

    val sent = scope.launch {
        try {
            for (line in outbox) {
                output.write(line)
                output.flush()
            }
        } catch (failed: IOException) {
            record("write error ${failed.summary()}")
        } finally {
            socket.close()
        }
    }

    fun enqueue(line: String): Boolean = frameOf(line)?.let(::send) == true

    fun send(frame: ByteArray): Boolean = outbox.trySend(frame).isSuccess

    fun record(cause: String) {
        this.cause.compareAndSet(null, cause)
    }

    fun finish() {
        pipesJob.cancel()
        outbox.close()
    }

    fun close(cause: String) {
        record(cause)
        finish()
        socket.close()
    }
}

internal fun Map<Stream, Conversation>.ownedBy(session: Conversation) = filterValues { it === session }.keys
