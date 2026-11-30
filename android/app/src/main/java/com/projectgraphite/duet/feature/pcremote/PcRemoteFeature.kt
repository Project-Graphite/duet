package com.projectgraphite.duet.feature.pcremote

import android.content.Intent
import android.os.Handler
import android.os.Looper
import android.widget.Toast
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.serialization.json.JsonObject

class PcRemoteFeature(private val host: FeatureHost) : Feature {
    private val main = Handler(Looper.getMainLooper())
    private val pending = PendingLinks()

    override val messageTypes = setOf("openUrlResult")

    override fun disconnected() = pending.clear()

    override fun receive(type: String, body: JsonObject) {
        val result = body.decode<OpenUrlResult>()
        if (pending.finish(result.request)) say(result.message(host.connectedPc.value?.name ?: "your PC"))
    }

    fun press(key: String) {
        host.post(PcMediaKey(key))
    }

    fun openOnPc(intent: Intent) {
        val url = firstLink(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString())
        if (url == null) {
            say("No link to open.")
            return
        }
        val request = pending.begin()
        if (!host.post(OpenUrl(request, url))) {
            pending.finish(request)
            say(host.status.value.unavailable ?: LinkService.NOT_CONNECTED)
            return
        }
        main.postDelayed({ if (pending.finish(request)) say("Your PC did not answer.") }, ANSWER_MILLIS)
    }

    private fun say(message: String) {
        main.post { Toast.makeText(host.context, message, Toast.LENGTH_LONG).show() }
    }

    override val home: Flow<FeatureHome> = host.status.map { link ->
        FeatureHome(widgets = if (link.state == LinkState.Connected) listOf(DashWidget("pcMedia", "PC media", true) { PcMediaWidget(this) }) else emptyList())
    }

    private companion object {
        const val ANSWER_MILLIS = 10_000L
    }
}
