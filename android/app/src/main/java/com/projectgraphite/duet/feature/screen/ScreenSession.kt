package com.projectgraphite.duet.feature.screen

import android.content.Context
import android.graphics.Point
import android.hardware.display.DisplayManager
import android.os.Handler
import android.os.HandlerThread
import android.os.PowerManager
import android.os.SystemClock
import android.util.DisplayMetrics
import android.view.Display
import android.view.Surface
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.capture.ScreenCapture
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_FPS
import com.projectgraphite.duet.core.link.AWAY_MAX_VIDEO_SIDE
import com.projectgraphite.duet.core.link.Stream
import com.projectgraphite.duet.core.media.VideoEncoder
import com.projectgraphite.duet.core.media.VideoSize
import com.projectgraphite.duet.core.media.fitVideo
import com.projectgraphite.duet.core.protocol.BitrateControl
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import kotlin.math.max
import kotlin.math.roundToInt

class ScreenSession(
    context: Context,
    private val stream: Stream,
    private val request: ScreenStreamRequest,
    private val scope: CoroutineScope,
    private val capture: ScreenCapture,
    private val control: ScreenControl,
) {
    private val displays = context.getSystemService(DisplayManager::class.java)
    @Suppress("DEPRECATION")
    private val keepScreenOn = context.getSystemService(PowerManager::class.java)
        .newWakeLock(PowerManager.SCREEN_DIM_WAKE_LOCK, "duet:screen-mirror").apply { setReferenceCounted(false) }
    private val thread = HandlerThread("duet-screen").apply { start() }
    private val handler = Handler(thread.looper)
    @Volatile private var encoder: VideoEncoder? = null
    private var inputSurface: Surface? = null
    private var size: VideoSize? = null
    private var refresh = 0
    private var fps = request.fps
    @Volatile private var bitrate = request.bitrate
    @Volatile private var closed = false

    private val listener = object : DisplayManager.DisplayListener {
        override fun onDisplayAdded(displayId: Int) = Unit

        override fun onDisplayRemoved(displayId: Int) = Unit

        override fun onDisplayChanged(displayId: Int) {
            if (displayId == Display.DEFAULT_DISPLAY) follow()
        }
    }

    @Synchronized
    fun prepare(): Boolean {
        if (closed) return false
        val display = displays.getDisplay(Display.DEFAULT_DISPLAY)
        val next = VideoEncoder(stream, ::lost)
        encoder = next
        val fitted = fit(display, next)
        refresh = display.supportedModes.filter { it.physicalWidth == display.mode.physicalWidth && it.physicalHeight == display.mode.physicalHeight }
            .maxOf { it.refreshRate }.roundToInt()
        fps = minOf(request.fps, refresh, if (stream.route == RouteKind.Away) AWAY_MAX_VIDEO_FPS else request.fps)
        val surface = next.configure(fitted, fps, bitrate, REPEAT_MICROS) ?: return false
        inputSurface = surface
        size = fitted
        return capture.show(fitted, density(display), surface)
    }

    @Synchronized
    fun start(controlActive: Boolean) {
        val shown = size?.takeUnless { closed } ?: return
        keepScreenOn.acquire()
        stream.ready(ScreenReady("h264", shown.width, shown.height, fps, controlActive, refresh))
        encoder?.start()
        displays.registerDisplayListener(listener, handler)
        follow()
    }

    suspend fun keepAlive() {
        if (!request.keepAlive) return
        while (true) {
            delay(KEEP_ALIVE_MILLIS)
            val active = encoder ?: return
            if (SystemClock.elapsedRealtime() - active.lastOutput >= KEEP_ALIVE_MILLIS) {
                stream.packet(Stream.KEEP_ALIVE, 0, byteArrayOf())
            }
        }
    }

    fun control(type: String, body: JsonObject) {
        when (type) {
            "keyframe" -> encoder?.keyframe()
            "bitrate" -> body.decode<BitrateControl>().value.let { value ->
                bitrate = value
                encoder?.bitrate(value)
            }
            else -> control.handle(type, body)
        }
    }

    fun lost(cause: String) {
        scope.launch { stream.end("capture-lost", cause) }
    }

    @Synchronized
    fun close() {
        closed = true
        displays.unregisterDisplayListener(listener)
        if (inputSurface != null) capture.hide()
        inputSurface?.release()
        encoder?.release()
        encoder = null
        if (keepScreenOn.isHeld) keepScreenOn.release()
        thread.quitSafely()
    }

    @Synchronized
    private fun follow() {
        if (closed) return
        val current = encoder ?: return
        val display = displays.getDisplay(Display.DEFAULT_DISPLAY)
        val fitted = fit(display, current)
        if (fitted == size) return
        val next = VideoEncoder(stream, ::lost)
        val surface = next.configure(fitted, fps, bitrate, REPEAT_MICROS)
        if (surface == null) {
            next.release()
            return lost("the encoder rejected ${fitted.width}x${fitted.height} after the screen turned")
        }
        if (!capture.show(fitted, density(display), surface)) {
            surface.release()
            next.release()
            return lost("Android stopped the screen capture")
        }
        current.release()
        inputSurface?.release()
        inputSurface = surface
        encoder = next
        size = fitted
        next.start()
    }

    @Suppress("DEPRECATION")
    private fun fit(display: Display, encoder: VideoEncoder): VideoSize {
        val real = Point().also(display::getRealSize)
        val video = encoder.capabilities.videoCapabilities!!
        return fitVideo(
            VideoSize(real.x, real.y),
            if (stream.route == RouteKind.Away) request.maxSize.coerceAtMost(AWAY_MAX_VIDEO_SIDE) else request.maxSize,
            max(video.widthAlignment, video.heightAlignment),
        )
    }

    @Suppress("DEPRECATION")
    private fun density(display: Display) = DisplayMetrics().also(display::getRealMetrics).densityDpi

    private companion object {
        const val REPEAT_MICROS = 100_000L
        const val KEEP_ALIVE_MILLIS = 5_000L
    }
}
