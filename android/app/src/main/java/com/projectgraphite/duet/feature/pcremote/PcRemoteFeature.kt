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
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonObject

class LinkToOpen(val url: String, val pcName: String)

class PcRemoteFeature(private val host: FeatureHost) : Feature {
    private val main = Handler(Looper.getMainLooper())
    private val pending = PendingLinks()

    override val messageTypes = setOf("openUrlResult")

    override fun disconnected() {
        if (pending.clear()) say(NO_ANSWER)
    }

    override fun receive(type: String, body: JsonObject) {
        val result = body.decode<OpenUrlResult>()
        if (pending.finish(result.request)) say(result.message(host.connectedPc.value?.name ?: "your PC"))
    }

    fun press(key: String) {
        host.post(PcMediaKey(key))
    }

    fun linkToOpen(intent: Intent): LinkToOpen? {
        val url = firstLink(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString())
        val unavailable = host.status.value.unavailable
        when {
            url == null -> say("No link to open.")
            unavailable != null -> say(unavailable)
            !pcUnderstandsRemote(host.connectedPcApp.value) -> say("Update Duet on your PC to use this.")
            else -> return LinkToOpen(url, host.connectedPc.value?.name ?: "your PC")
        }
        return null
    }

    fun openOnPc(url: String) {
        val request = pending.begin()
        if (!host.post(OpenUrl(request, url))) {
            pending.finish(request)
            say(host.status.value.unavailable ?: LinkService.NOT_CONNECTED)
            return
        }
        main.postDelayed({ if (pending.finish(request)) say(NO_ANSWER) }, ANSWER_MILLIS)
    }

    private fun say(message: String) {
        main.post { Toast.makeText(host.context, message, Toast.LENGTH_LONG).show() }
    }

    override val home: Flow<FeatureHome> = combine(host.status, host.connectedPcApp) { link, pcApp ->
        FeatureHome(widgets = if (link.state == LinkState.Connected && pcUnderstandsRemote(pcApp)) listOf(DashWidget("pcMedia", "PC media") { PcMediaWidget(this) }) else emptyList())
    }

    private companion object {
        const val ANSWER_MILLIS = 10_000L
        const val NO_ANSWER = "Your PC did not answer."
    }
}
