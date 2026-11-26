package com.projectgraphite.duet.feature.clipboard

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Handler
import android.os.Looper
import android.widget.Toast
import com.projectgraphite.duet.core.CONNECT_FIRST
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.core.link.fitsOnOneLine
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.serialization.json.JsonObject

enum class ClipboardSend(val message: String) {
    Sent("Copied to your PC's clipboard"),
    NotConnected(LinkService.NOT_CONNECTED),
    TooLarge("Too much text to send. Share it as a file instead."),
}

class ClipboardFeature(private val host: FeatureHost) : Feature {
    private val mainHandler = Handler(Looper.getMainLooper())

    override val messageTypes = setOf("clipboard")

    override fun receive(type: String, body: JsonObject) {
        body.decode<Clipboard>().text.let { text ->
            mainHandler.post { host.context.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("Duet", text)) }
        }
    }

    fun send(text: String): ClipboardSend {
        val line = DuetJson.encodeToString(Clipboard(text))
        if (!fitsOnOneLine(line)) return ClipboardSend.TooLarge
        return if (host.send(line)) ClipboardSend.Sent else ClipboardSend.NotConnected
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString() ?: return false
        Toast.makeText(context, send(text).message, Toast.LENGTH_SHORT).show()
        return true
    }

    override val home: Flow<FeatureHome> = host.connectedPc.map { pc ->
        FeatureHome(
            card = FeatureCard(
                title = "Clipboard",
                status = "Text you copy on your PC lands on this phone. Send this phone's copied text the other way.",
                action = HomeAction("Send clipboard to PC", if (pc == null) CONNECT_FIRST else null) {
                    val context = host.context
                    val text = context.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(context)?.toString()
                    Toast.makeText(context, if (text.isNullOrEmpty()) "Your clipboard is empty" else send(text).message, Toast.LENGTH_SHORT).show()
                },
            ),
        )
    }
}
