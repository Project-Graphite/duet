package com.projectgraphite.duet.feature.pcremote

import android.content.Intent
import com.projectgraphite.duet.R
import android.os.Handler
import android.os.Looper
import android.widget.Toast
import androidx.compose.ui.graphics.ImageBitmap
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.media.pictureFrom
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.serialization.json.JsonObject

class LinkToOpen(val url: String, val pcName: String)

class PcTrack(val title: String, val artist: String, val playing: Boolean, val art: ImageBitmap?)

class PcRemoteFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val main = Handler(Looper.getMainLooper())
    private val pending = PendingLinks()

    private val _playing = MutableStateFlow<PcTrack?>(null)
    val playing: StateFlow<PcTrack?> = _playing.asStateFlow()

    override val messageTypes = setOf("openUrlResult", "pcPlaying")

    override fun disconnected() {
        _playing.value = null
        if (pending.clear()) say(context.getString(R.string.pcremote_no_answer))
    }

    override fun receive(type: String, body: JsonObject) {
        if (type == "pcPlaying") {
            val now = body.decode<PcPlaying>()
            _playing.value = now.title?.let { PcTrack(it.take(MAX_TEXT), now.artist.orEmpty().take(MAX_TEXT), now.playing, now.art?.let(::pictureFrom)) }
            return
        }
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
        const val MAX_TEXT = 200
    }
}
