package com.projectgraphite.duet.feature.ring

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.MediaPlayer
import android.media.RingtoneManager
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import java.io.IOException

fun alarmRaised(before: Int, after: Int, max: Int) = after == max || after > before

class Ringer(private val context: Context, private val onChange: (ringing: Boolean, error: String?) -> Unit) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private val handler = Handler(Looper.getMainLooper())
    private val timeout = Runnable { silence() }
    @Volatile private var player: MediaPlayer? = null
    val ringing: Boolean get() = player != null
    private var previousVolume = 0

    fun start() {
        handler.post { play() }
    }

    fun stop() {
        handler.post { silence() }
    }

    private fun play() {
        if (player != null) return
        previousVolume = audio.getStreamVolume(AudioManager.STREAM_ALARM)
        val loudest = audio.getStreamMaxVolume(AudioManager.STREAM_ALARM)
        audio.setStreamVolume(AudioManager.STREAM_ALARM, loudest, 0)
        if (!alarmRaised(previousVolume, audio.getStreamVolume(AudioManager.STREAM_ALARM), loudest)) return onChange(false, "blocked")
        val next = MediaPlayer()
        try {
            next.setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
            next.setDataSource(
                context,
                listOf(RingtoneManager.TYPE_ALARM, RingtoneManager.TYPE_RINGTONE)
                    .firstOrNull { RingtoneManager.getActualDefaultRingtoneUri(context, it) != null }
                    ?.let(RingtoneManager::getDefaultUri) ?: Settings.System.DEFAULT_NOTIFICATION_URI,
            )
            next.isLooping = true
            next.prepare()
        } catch (unplayable: IOException) {
            next.release()
            audio.setStreamVolume(AudioManager.STREAM_ALARM, previousVolume, 0)
            onChange(false, "no-sound")
            return
        }
        next.start()
        player = next
        handler.postDelayed(timeout, RING_MILLIS)
        onChange(true, null)
    }

    private fun silence() {
        val current = player ?: return
        handler.removeCallbacks(timeout)
        current.stop()
        current.release()
        player = null
        audio.setStreamVolume(AudioManager.STREAM_ALARM, previousVolume, 0)
        onChange(false, null)
    }

    private companion object {
        const val RING_MILLIS = 60_000L
    }
}
