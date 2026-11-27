package com.projectgraphite.duet.feature.clipboard

import android.app.PendingIntent
import android.content.ClipData
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Handler
import android.os.Looper
import android.os.PersistableBundle
import android.widget.Toast
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.fitsOnOneLine
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.toggle
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.launch
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonObject

enum class ClipboardSend(val message: String?) {
    Sent("Sent to your PC"),
    Unchanged(null),
    Empty("Clipboard is empty"),
    Sensitive("Not sent: marked private"),
    Off("Clipboard sync is off"),
    NotConnected("Not connected to your PC"),
    TooLarge("Too long to send. Share it as a file."),
}

class ClipboardFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val mainHandler = Handler(Looper.getMainLooper())
    @Volatile private var lastSeen: String? = null

    override val messageTypes = setOf("clipboard")
    override val actions = setOf(SEND_CLIPBOARD)

    override val settings = listOf(toggle(SYNC, "Keep both clipboards in sync", Owner.Pc, true))

    override val quickActions = listOf(
        QuickAction("Send clipboard") {
            PendingIntent.getActivity(it, 0, Intent(it, ClipboardSendActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        },
    )

    override fun receive(type: String, body: JsonObject) {
        if (!host.settings.isOn(SYNC)) return
        val text = body.decode<Clipboard>().text
        lastSeen = text
        mainHandler.post {
            val clip = ClipData.newPlainText("Duet", text)
            clip.description.extras = PersistableBundle().apply { putBoolean(ClipDescription.EXTRA_IS_REMOTE_DEVICE, true) }
            context.getSystemService(ClipboardManager::class.java).setPrimaryClip(clip)
        }
    }

    override fun start(scope: CoroutineScope) {
        val control = host.control ?: return
        scope.launch {
            control.copied.collect {
                delay(SETTLE_MILLIS)
                if (host.settings.isOn(SYNC)) control.readClipboard { clip -> sendClip(clip, context, onlyIfChanged = true) }
            }
        }
    }

    override fun perform(intent: Intent) {
        sendClipboard(context, onlyIfChanged = false).message?.let { Toast.makeText(context, it, Toast.LENGTH_SHORT).show() }
    }

    override fun focused(context: Context) {
        if (host.settings.isOn(SYNC) && host.status.value.state == LinkState.Connected) sendClipboard(context, onlyIfChanged = true)
    }

    fun sendClipboard(context: Context, onlyIfChanged: Boolean) = sendClip(context.getSystemService(ClipboardManager::class.java).primaryClip, context, onlyIfChanged)

    private fun sendClip(primary: ClipData?, context: Context, onlyIfChanged: Boolean): ClipboardSend {
        val clip = primary?.takeIf { it.itemCount > 0 }
        val text = clip?.getItemAt(0)?.coerceToText(context)?.toString()
        return when {
            text.isNullOrEmpty() -> ClipboardSend.Empty
            clip.description.extras?.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE) == true -> ClipboardSend.Sensitive
            onlyIfChanged && text == lastSeen -> ClipboardSend.Unchanged
            else -> send(text).also { if (it == ClipboardSend.Sent) lastSeen = text }
        }
    }

    fun send(text: String): ClipboardSend {
        if (!host.settings.isOn(SYNC)) return ClipboardSend.Off
        val line = DuetJson.encodeToString(Clipboard(text))
        if (!fitsOnOneLine(line)) return ClipboardSend.TooLarge
        return if (host.send(line)) ClipboardSend.Sent else ClipboardSend.NotConnected
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString() ?: return false
        send(text).message?.let { Toast.makeText(context, it, Toast.LENGTH_SHORT).show() }
        return true
    }

    override val home: Flow<FeatureHome> = combine(host.status, host.settings.on(SYNC)) { link, sync ->
        FeatureHome(
            card = FeatureCard(
                "Clipboard",
                when {
                    link.state != LinkState.Connected -> "Not connected"
                    sync -> "In sync"
                    else -> "Off"
                },
                if (sync && link.state == LinkState.Connected) Tone.Live else Tone.Calm,
                listOf(HomeAction("Send clipboard now", link.unavailable ?: if (sync) null else "Sync is off") { sendClipboard(context, onlyIfChanged = false).message?.let { Toast.makeText(context, it, Toast.LENGTH_SHORT).show() } }),
            ),
        )
    }

    private companion object {
        const val SYNC = "clipboard.sync"
        const val SETTLE_MILLIS = 150L
        const val SEND_CLIPBOARD = "com.projectgraphite.duet.SEND_CLIPBOARD"
    }
}
