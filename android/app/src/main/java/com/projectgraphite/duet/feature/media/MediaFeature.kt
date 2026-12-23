package com.projectgraphite.duet.feature.media

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.R
import android.content.ComponentName
import android.graphics.Bitmap
import android.media.MediaMetadata
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.os.Handler
import android.os.Looper
import android.util.Base64
import androidx.core.graphics.scale
import com.projectgraphite.duet.core.DashWidget
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.link.NotificationMirror
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.map
import kotlinx.serialization.json.JsonObject
import java.io.ByteArrayOutputStream

class MediaFeature(private val host: FeatureHost, private val access: Need) : Feature {
    private val context = host.context
    private val main = Handler(Looper.getMainLooper())
    private val sessions = context.getSystemService(MediaSessionManager::class.java)
    private val component = ComponentName(context, NotificationMirror::class.java)
    @Volatile private var controller: MediaController? = null
    @Volatile private var artFor: String? = null
    @Volatile private var art: String? = null

    private val _playing = MutableStateFlow<NowPlaying?>(null)
    val playing: StateFlow<NowPlaying?> = _playing.asStateFlow()

    override val messageTypes = setOf("mediaControl")

    private val callback = object : MediaController.Callback() {
        override fun onPlaybackStateChanged(state: PlaybackState?) = publish()

        override fun onMetadataChanged(metadata: MediaMetadata?) = publish()

        override fun onSessionDestroyed() = choose(sessions.getActiveSessions(component))
    }

    private val changed = MediaSessionManager.OnActiveSessionsChangedListener { choose(it.orEmpty()) }

    fun listening() {
        sessions.addOnActiveSessionsChangedListener(changed, component, main)
        choose(sessions.getActiveSessions(component))
    }

    override fun connected(route: RouteKind) = send(_playing.value)

    override fun moved(route: RouteKind) {
        if (!host.savingData) send(_playing.value)
    }

    override fun receive(type: String, body: JsonObject) {
        val request = body.decode<MediaControl>()
        main.post { control(request.action, request.positionMs) }
    }

    fun control(action: String, positionMs: Long? = null) {
        val controls = controller?.transportControls ?: return
        when (action) {
            "play" -> controls.play()
            "pause" -> controls.pause()
            "next" -> controls.skipToNext()
            "previous" -> controls.skipToPrevious()
            "seek" -> positionMs?.let { controls.seekTo(it.coerceAtLeast(0)) }
        }
    }

    override val home: Flow<FeatureHome> = playing.map { now ->
        FeatureHome(needs = listOf(access), widgets = if (now == null) emptyList() else listOf(DashWidget("media", context.getString(R.string.media_phone_media)) { NowPlayingWidget(this) }))
    }

    private fun choose(controllers: List<MediaController>) {
        val next = controllers.firstOrNull { it.playbackState?.state == PlaybackState.STATE_PLAYING } ?: controllers.firstOrNull()
        if (next?.sessionToken != controller?.sessionToken) {
            controller?.unregisterCallback(callback)
            controller = next
            next?.registerCallback(callback, main)
        }
        publish()
    }

    private fun publish() {
        val active = controller
        val metadata = active?.metadata
        val state = active?.playbackState
        val title = metadata?.getString(MediaMetadata.METADATA_KEY_TITLE)?.take(MAX_TEXT)
        val now = if (active == null || title.isNullOrBlank()) {
            null
        } else {
            val identity = "${active.packageName}/$title/${metadata.getString(MediaMetadata.METADATA_KEY_ALBUM)}"
            if (identity != artFor) {
                artFor = identity
                art = (metadata.getBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART) ?: metadata.getBitmap(MediaMetadata.METADATA_KEY_ART))?.let(::jpeg)
            }
            NowPlaying(
                app = runCatching { context.packageManager.let { it.getApplicationLabel(it.getApplicationInfo(active.packageName, 0)).toString() } }.getOrDefault(active.packageName),
                title = title,
                artist = metadata.getString(MediaMetadata.METADATA_KEY_ARTIST).orEmpty().take(MAX_TEXT),
                album = metadata.getString(MediaMetadata.METADATA_KEY_ALBUM).orEmpty().take(MAX_TEXT),
                durationMs = metadata.getLong(MediaMetadata.METADATA_KEY_DURATION).coerceAtLeast(0),
                positionMs = state?.position?.coerceAtLeast(0) ?: 0,
                playing = state?.state == PlaybackState.STATE_PLAYING,
                art = art,
            )
        }
        if (now == _playing.value) return
        _playing.value = now
        send(now)
    }

    private fun send(now: NowPlaying?) {
        if (now == null) host.post(NothingPlaying()) else host.post(if (host.savingData) now.copy(art = null) else now)
    }

    private fun jpeg(bitmap: Bitmap): String? {
        val side = minOf(ART_PIXELS, maxOf(bitmap.width, bitmap.height))
        val scaled = if (bitmap.width >= bitmap.height) bitmap.scale(side, (side * bitmap.height / bitmap.width).coerceAtLeast(1)) else bitmap.scale((side * bitmap.width / bitmap.height).coerceAtLeast(1), side)
        return generateSequence(ART_QUALITY) { it - 15 }.takeWhile { it > 20 }
            .map { quality -> ByteArrayOutputStream().also { scaled.compress(Bitmap.CompressFormat.JPEG, quality, it) }.toByteArray() }
            .firstOrNull { it.size <= MAX_ART_BYTES }
            ?.let { Base64.encodeToString(it, Base64.NO_WRAP) }
    }

    private companion object {
        const val MAX_TEXT = 200
        const val ART_PIXELS = 256
        const val ART_QUALITY = 85
        const val MAX_ART_BYTES = 48 * 1024
    }
}
