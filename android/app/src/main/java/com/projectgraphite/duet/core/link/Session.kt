package com.projectgraphite.duet.core.link

import android.util.Log
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.LOG_TAG

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.IOException
import java.io.OutputStream
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.SSLSocket

internal interface SessionStreamFeature : Feature {
    fun sessionChanged(session: Session?)
    fun receive(session: Session, type: String, body: JsonObject)
    fun stream(session: Session, type: String, body: JsonObject): suspend (Stream) -> Unit
}

internal class Session(private val socket: SSLSocket, private val output: OutputStream, val pcId: String, val route: RouteKind, scope: CoroutineScope) {
    private val outbox = Channel<String>(Channel.UNLIMITED)
    private val cause = AtomicReference<String?>(null)

    private val pipesJob = Job(scope.coroutineContext[Job])
    private val pipes = CoroutineScope(scope.coroutineContext + pipesJob)

    private val pipeRooms = ConcurrentHashMap.newKeySet<String>()

    fun openPipe(room: String, bridge: suspend () -> Unit) {
        if (!pipeRooms.add(room)) return
        pipes.launch { bridge() }.invokeOnCompletion { pipeRooms -= room }
    }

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

    fun enqueue(line: String): Boolean {
        if (!fitsOnOneLine(line)) {
            Log.i(LOG_TAG, "Dropped a message of ${line.length} characters that does not fit on one line")
            return false
        }
        return outbox.trySend(line).isSuccess
    }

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
