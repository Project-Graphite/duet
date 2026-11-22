package com.projectgraphite.duet.link

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.MediaPlayer
import android.media.RingtoneManager
import android.os.Handler
import android.os.Looper

class Ringer(private val context: Context, private val onChange: (Boolean) -> Unit) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private val handler = Handler(Looper.getMainLooper())
    private val timeout = Runnable { silence() }
    private var player: MediaPlayer? = null
    private var previousVolume = 0

    fun start() {
        handler.post { play() }
    }

    fun stop() {
        handler.post { silence() }
    }

    private fun play() {
        if (player != null) return
        val tone = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM) ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
        previousVolume = audio.getStreamVolume(AudioManager.STREAM_ALARM)
        audio.setStreamVolume(AudioManager.STREAM_ALARM, audio.getStreamMaxVolume(AudioManager.STREAM_ALARM), 0)
        player = MediaPlayer().apply {
            setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
            setDataSource(context, tone)
            isLooping = true
            prepare()
            start()
        }
        handler.postDelayed(timeout, RING_MILLIS)
        onChange(true)
    }

    private fun silence() {
        val current = player ?: return
        handler.removeCallbacks(timeout)
        current.stop()
        current.release()
        player = null
        audio.setStreamVolume(AudioManager.STREAM_ALARM, previousVolume, 0)
        onChange(false)
    }

    private companion object {
        const val RING_MILLIS = 60_000L
    }
}
