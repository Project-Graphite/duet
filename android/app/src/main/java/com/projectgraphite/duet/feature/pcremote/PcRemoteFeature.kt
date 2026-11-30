package com.projectgraphite.duet.feature.pcremote

import android.content.Context
import android.content.Intent
import android.os.Handler
import android.os.Looper
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.serialization.json.JsonObject
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong

class PcRemoteFeature(private val host: FeatureHost) : Feature {
    private val main = Handler(Looper.getMainLooper())
    private val pending = ConcurrentHashMap.newKeySet<Long>()
    private val requests = AtomicLong()

    override val messageTypes = setOf("openUrlResult")

    override fun disconnected() = pending.clear()

    override fun receive(type: String, body: JsonObject) {
        val result = body.decode<OpenUrlResult>()
        if (pending.remove(result.request)) host.feedback(result.message(host.connectedPc.value?.name ?: "your PC"))
    }

    fun press(key: String) {
        host.post(PcMediaKey(key))
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val url = firstLink(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString())
        if (url == null) {
            host.feedback("No link to open.")
            return true
        }
        val request = requests.incrementAndGet()
        pending.add(request)
        if (!host.post(OpenUrl(request, url))) {
            pending.remove(request)
            host.feedback("Not connected to your PC")
            return true
        }
        main.postDelayed({ if (pending.remove(request)) host.feedback("Your PC did not answer.") }, ANSWER_MILLIS)
        return true
    }

    override val home: Flow<FeatureHome> = host.status.map { link ->
        FeatureHome(widgets = if (link.state == LinkState.Connected) listOf(DashWidget("pcMedia", "PC media", true) { PcMediaWidget(this) }) else emptyList())
    }

    private companion object {
        const val ANSWER_MILLIS = 10_000L
    }
}
