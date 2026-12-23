package com.projectgraphite.duet.core.link

import android.content.Context
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.RouteKind
import java.util.concurrent.ConcurrentHashMap

internal class Streams(context: Context) {
    private val wifiLock = StreamWifiLock(context)
    private val open = ConcurrentHashMap<Stream, Conversation>()
    private val owners = ConcurrentHashMap<Stream, Feature>()
    private val ended = object : LinkedHashMap<String, String>() {
        override fun removeEldestEntry(eldest: Map.Entry<String, String>) = size > REMEMBERED
    }

    val idle get() = open.isEmpty()
    val all: Set<Stream> get() = open.keys

    fun of(conversation: Conversation) = open.ownedBy(conversation)

    fun ofPc(pcId: String) = open.filterValues { it.pcId == pcId }.keys

    fun of(feature: Feature) = owners.filterValues { it === feature }.keys

    fun end(id: String) {
        synchronized(ended) { find(id).also { if (it == null) ended.putIfAbsent(id, Stream.STOPPED_ON_PHONE) } }?.close("the PC ended the stream")
    }

    suspend fun serve(stream: Stream, conversation: Conversation, owner: Feature, run: suspend (Stream) -> Unit) {
        val over = synchronized(ended) {
            ended[stream.id] ?: null.also {
                open[stream] = conversation
                owners[stream] = owner
            }
        }
        if (over != null) return stream.reject(over)
        try {
            wifiLock.hold(stream, stream.route == RouteKind.WiFi)
            run(stream)
        } finally {
            synchronized(ended) {
                open.remove(stream)
                owners.remove(stream)
                stream.id?.let { ended[it] = stream.endReason }
            }
            wifiLock.hold(stream, false)
        }
    }

    suspend fun rejoin(id: String, conversation: Conversation, next: Stream.Wire) {
        val stream = synchronized(ended) { find(id)?.takeIf { open[it] === conversation } ?: return next.reject(ended[id] ?: Stream.STOPPED_ON_PHONE) }
        wifiLock.hold(stream, next.route == RouteKind.WiFi)
        stream.rejoin(next)
    }

    private fun find(id: String) = open.keys.find { it.id == id }

    private companion object {
        const val REMEMBERED = 32
    }
}
