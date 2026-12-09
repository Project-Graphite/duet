package com.projectgraphite.duet.feature.pcremote

import android.content.Intent
import com.projectgraphite.duet.R
import android.os.Handler
import android.os.Looper
import android.widget.Toast
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.serialization.json.JsonObject

class LinkToOpen(val url: String, val pcName: String)

class PcRemoteFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val main = Handler(Looper.getMainLooper())
    private val pending = PendingLinks()

    override val messageTypes = setOf("openUrlResult")

    override fun disconnected() {
        if (pending.clear()) say(context.getString(R.string.pcremote_no_answer))
    }

    override fun receive(type: String, body: JsonObject) {
        val result = body.decode<OpenUrlResult>()
        if (pending.finish(result.request)) say(result.message(host.connectedPc.value?.name ?: context.getString(R.string.pcremote_your_pc)).resolve(context))
    }

    fun press(key: String) {
        host.post(PcMediaKey(key))
    }

    fun linkToOpen(intent: Intent): LinkToOpen? {
        val url = firstLink(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString())
        val unavailable = host.status.value.unavailable
        when {
            url == null -> say(context.getString(R.string.pcremote_no_link))
            unavailable != null -> say(unavailable.resolve(context))
            !pcUnderstandsRemote(host.connectedPcApp.value) -> say(context.getString(R.string.pcremote_update_pc))
            else -> return LinkToOpen(url, host.connectedPc.value?.name ?: context.getString(R.string.pcremote_your_pc))
        }
        return null
    }

    fun openOnPc(url: String) {
        val request = pending.begin()
        if (!host.post(OpenUrl(request, url))) {
            pending.finish(request)
            say(host.status.value.unavailable?.resolve(context) ?: context.getString(R.string.not_connected_to_pc))
            return
        }
        main.postDelayed({ if (pending.finish(request)) say(context.getString(R.string.pcremote_no_answer)) }, ANSWER_MILLIS)
    }

    private fun say(message: String) {
        main.post { Toast.makeText(context, message, Toast.LENGTH_LONG).show() }
    }

    private companion object {
        const val ANSWER_MILLIS = 10_000L
    }
}
