package com.projectgraphite.duet.core.capture

import android.app.Activity
import android.app.ActivityManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.projection.MediaProjection
import android.media.projection.MediaProjectionConfig
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.Surface
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.OneTimeGrants
import com.projectgraphite.duet.core.media.VideoSize
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

class ScreenCapture(private val context: Context, private val foreground: (type: Int, active: Boolean) -> Unit) {
    private val manager = context.getSystemService(MediaProjectionManager::class.java)
    private val main = Handler(Looper.getMainLooper())
    private val obtaining = Mutex()
    private val users = mutableMapOf<Any, () -> Unit>()
    private var projection: MediaProjection? = null
    private var display: VirtualDisplay? = null
    @Volatile private var answer: CompletableDeferred<MediaProjection?>? = null
    @Volatile private var shown: CompletableDeferred<Unit>? = null
    private val consentActivity = Intent(context, CaptureActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)

    private val _waiting = MutableStateFlow<String?>(null)
    val waiting: StateFlow<String?> = _waiting.asStateFlow()

    suspend fun acquire(user: Any, request: String, pending: (reason: String) -> Unit, lost: () -> Unit): MediaProjection? = obtaining.withLock {
        val granted = synchronized(this) { projection } ?: try {
            obtain(request, pending)
        } catch (cancelled: CancellationException) {
            synchronized(this) {
                if (users.isEmpty()) projection?.let { unowned ->
                    stopped()
                    unowned.stop()
                }
            }
            throw cancelled
        } ?: return@withLock null
        synchronized(this) { users[user] = lost }
        granted
    }

    @Synchronized
    fun release(user: Any) {
        if (users.remove(user) == null || users.isNotEmpty()) return
        val ending = projection ?: return
        stopped()
        ending.stop()
    }

    @Synchronized
    fun show(size: VideoSize, dpi: Int, surface: Surface) {
        val current = projection ?: return
        display?.apply {
            resize(size.width, size.height, dpi)
            setSurface(surface)
        } ?: run {
            display = current.createVirtualDisplay("Duet", size.width, size.height, dpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, surface, null, null)
        }
    }

    @Synchronized
    fun hide() {
        display?.setSurface(null)
    }

    fun allow() = context.startActivity(consentActivity)

    fun consentIntent(): Intent {
        shown?.complete(Unit)
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) manager.createScreenCaptureIntent(MediaProjectionConfig.createConfigForDefaultDisplay())
        else manager.createScreenCaptureIntent()
    }

    @Synchronized
    fun answer(code: Int, data: Intent?) {
        val waiting = answer ?: return
        if (code != Activity.RESULT_OK || data == null) {
            waiting.complete(null)
            return
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) foreground(ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION, true)
        val granted = manager.getMediaProjection(code, data)!!
        granted.registerCallback(object : MediaProjection.Callback() {
            override fun onStop() = stoppedByAndroid(granted)
        }, main)
        projection = granted
        waiting.complete(granted)
    }

    private suspend fun obtain(request: String, pending: (reason: String) -> Unit): MediaProjection? = coroutineScope {
        val result = CompletableDeferred<MediaProjection?>()
        val dialog = CompletableDeferred<Unit>()
        answer = result
        shown = dialog
        val consent = launch {
            dialog.await()
            if (!OneTimeGrants.projectMedia(context)) pending("consent")
        }
        try {
            if (OneTimeGrants.overlay(context) || ActivityManager.RunningAppProcessInfo().also(ActivityManager::getMyMemoryState).importance == ActivityManager.RunningAppProcessInfo.IMPORTANCE_FOREGROUND) {
                allow()
            } else {
                pending("tap")
                _waiting.value = request
                DuetNotifications.showCaptureRequest(context, request, PendingIntent.getActivity(context, 0, consentActivity, PendingIntent.FLAG_IMMUTABLE))
            }
            result.await()
        } finally {
            consent.cancel()
            synchronized(this@ScreenCapture) { answer = null }
            shown = null
            _waiting.value = null
            DuetNotifications.cancelCaptureRequest(context)
        }
    }

    private fun stoppedByAndroid(ended: MediaProjection) {
        val lost = synchronized(this) {
            if (projection !== ended) return
            stopped()
            users.values.toList().also { users.clear() }
        }
        lost.forEach { it() }
    }

    private fun stopped() {
        projection = null
        display?.release()
        display = null
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) foreground(ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION, false)
    }
}
