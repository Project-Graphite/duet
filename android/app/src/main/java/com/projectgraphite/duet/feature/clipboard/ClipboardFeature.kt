package com.projectgraphite.duet.feature.clipboard

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.NEEDS_LOCAL
import android.app.PendingIntent
import android.content.ClipData
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.util.Base64
import androidx.core.content.FileProvider
import androidx.core.graphics.scale
import java.io.ByteArrayOutputStream
import java.io.File
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Handler
import android.os.Looper
import android.os.PersistableBundle
import android.provider.Settings
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.ui.design.DuetIcons
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.HomeAction
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.link.fitsOnOneLine
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.replacing
import com.projectgraphite.duet.feature.control.BANKING_SAFE
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.emitAll
import kotlinx.coroutines.flow.flow
import kotlinx.coroutines.flow.flowOf
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

enum class ClipboardSend(val message: String?) {
    Sent("Sent to your PC"),
    Unchanged(null),
    Empty("Clipboard is empty"),
    Sensitive("Not sent: marked private"),
    Off("Clipboard sync is off"),
    NotConnected("Not connected to your PC"),
    NeedsLocal(NEEDS_LOCAL),
    TooLarge("Too long to send. Share it as a file."),
}

class ClipboardFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val mainHandler = Handler(Looper.getMainLooper())
    @Volatile private var lastSeen: String? = null
    private val bankingSafe get() = host.settings.isOn(BANKING_SAFE)

    override val messageTypes = setOf("clipboard", "clipboardImage")
    override val actions = setOf(SEND_CLIPBOARD)
    override val module = Module("clipboard", "Clipboard", DuetIcons.clipboard)

    override val settings = ClipboardMode.entries.map { choice(it.value, it.label) }.let { choices ->
        listOf(pick(CLIPBOARD_MODE, "Clipboard sync", choices[ClipboardMode.Both.ordinal], *choices.toTypedArray()).replacing(SYNC, ClipboardMode::fromSync))
    }

    override val quickActions = listOf(
        QuickAction("clipboard", "Send clipboard") {
            PendingIntent.getActivity(it, 0, Intent(it, ClipboardSendActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        },
    )

    override fun receive(type: String, body: JsonObject) {
        if (type == "clipboardImage") {
            if (host.connectedRoute.value != RouteKind.Relay) receiveImage(body.decode())
            return
        }
        val clipboard = body.decode<Clipboard>()
        if (!mode().takesFromPc(clipboard.manual)) return
        lastSeen = clipboard.text
        mainHandler.post {
            val clip = ClipData.newPlainText("Duet", clipboard.text)
            clip.description.extras = PersistableBundle().apply { putBoolean(ClipDescription.EXTRA_IS_REMOTE_DEVICE, true) }
            context.getSystemService(ClipboardManager::class.java).setPrimaryClip(clip)
        }
    }

    override fun start(scope: CoroutineScope) {
        val control = host.control ?: return
        scope.launch {
            var asked = false
            control.copied.collectLatest { copy ->
                if (copy.manual) asked = true
                delay(SETTLE_MILLIS)
                val manual = asked
                asked = false
                if (host.status.value.state == LinkState.Connected && sendsToPc(manual)) {
                    control.readClipboard(manual) { clip ->
                        val result = sendClip(clip, context, onlyIfChanged = !manual, manual = manual)
                        if (manual && result == ClipboardSend.NeedsLocal) host.feedback(NEEDS_LOCAL)
                    }
                }
            }
        }
    }

    override fun perform(intent: Intent) {
        sendClipboard(context, onlyIfChanged = false, manual = true).message?.let(host::feedback)
    }

    override fun focused(context: Context) {
        if (sendsToPc(manual = false) && host.status.value.state == LinkState.Connected) sendClipboard(context, onlyIfChanged = true, manual = false)
    }

    fun sendClipboard(context: Context, onlyIfChanged: Boolean, manual: Boolean) =
        sendClip(context.getSystemService(ClipboardManager::class.java).primaryClip, context, onlyIfChanged, manual)

    private fun sendClip(primary: ClipData?, context: Context, onlyIfChanged: Boolean, manual: Boolean): ClipboardSend {
        val clip = primary?.takeIf { it.itemCount > 0 }
        val image = clip?.getItemAt(0)?.uri?.takeIf { clip.description.hasMimeType("image/*") }
        val text = if (image == null) clip?.getItemAt(0)?.coerceToText(context)?.toString() else null
        return when {
            image != null && clip.description.extras?.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE) == true -> ClipboardSend.Sensitive
            image != null -> sendImage(image, onlyIfChanged, manual)
            text.isNullOrEmpty() -> ClipboardSend.Empty
            clip?.description?.extras?.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE) == true -> ClipboardSend.Sensitive
            onlyIfChanged && text == lastSeen -> ClipboardSend.Unchanged
            else -> send(text, manual).also { if (it == ClipboardSend.Sent) lastSeen = text }
        }
    }

    private fun sendImage(image: Uri, onlyIfChanged: Boolean, manual: Boolean): ClipboardSend {
        if (host.connectedRoute.value == RouteKind.Relay) return ClipboardSend.NeedsLocal
        if (!sendsToPc(manual)) return ClipboardSend.Off
        val bytes = runCatching { context.contentResolver.openInputStream(image)?.use { it.readBytes() } }.getOrNull()?.takeIf { it.size <= MAX_IMAGE_SOURCE } ?: return ClipboardSend.Empty
        val key = bytes.contentHashCode().toString()
        if (onlyIfChanged && key == lastSeen) return ClipboardSend.Unchanged
        val bitmap = BitmapFactory.decodeByteArray(bytes, 0, bytes.size) ?: return ClipboardSend.Empty
        val line = generateSequence(bitmap) { it.scale((it.width * 3 / 4).coerceAtLeast(1), (it.height * 3 / 4).coerceAtLeast(1)) }
            .take(MAX_SHRINKS)
            .map { scaled -> DuetJson.encodeToString(ClipboardImage(Base64.encodeToString(ByteArrayOutputStream().also { scaled.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray(), Base64.NO_WRAP), manual)) }
            .firstOrNull(::fitsOnOneLine) ?: return ClipboardSend.TooLarge
        if (!host.send(line)) return ClipboardSend.NotConnected
        lastSeen = key
        return ClipboardSend.Sent
    }

    private fun receiveImage(image: ClipboardImage) {
        if (!mode().takesFromPc(image.manual)) return
        val bytes = runCatching { Base64.decode(image.png, Base64.NO_WRAP) }.getOrNull()?.takeIf { it.size <= MAX_IMAGE_BYTES } ?: return
        val folder = File(context.cacheDir, "clipboard").apply { mkdirs() }
        val file = File(folder, "clip-${System.currentTimeMillis()}.png")
        folder.listFiles().orEmpty().forEach(File::delete)
        file.writeBytes(bytes)
        lastSeen = bytes.contentHashCode().toString()
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.clips", file)
        mainHandler.post {
            val clip = ClipData.newUri(context.contentResolver, "Duet", uri)
            clip.description.extras = PersistableBundle().apply { putBoolean(ClipDescription.EXTRA_IS_REMOTE_DEVICE, true) }
            context.getSystemService(ClipboardManager::class.java).setPrimaryClip(clip)
        }
    }

    private fun send(text: String, manual: Boolean): ClipboardSend {
        if (!sendsToPc(manual)) return ClipboardSend.Off
        val line = DuetJson.encodeToString(Clipboard(text, manual))
        if (!fitsOnOneLine(line)) return ClipboardSend.TooLarge
        return if (host.send(line)) ClipboardSend.Sent else ClipboardSend.NotConnected
    }

    fun copyToPc(text: String) {
        send(text, manual = true).takeIf { it != ClipboardSend.Sent }?.message?.let(host::feedback)
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString() ?: return false
        send(text, manual = true).message?.let(host::feedback)
        return true
    }

    override val home: Flow<FeatureHome> =
        combine(host.status, host.settings.values.map { mode() }.distinctUntilChanged(), host.settings.on(BANKING_SAFE), flow { emitAll(host.control?.active ?: flowOf(false)) }) { link, mode, safe, watching ->
            val needsControl = mode.toPc && !safe && !watching
            FeatureHome(
                card = FeatureCard(
                    "Clipboard",
                    if (link.state == LinkState.Connected) mode.label else "Not connected",
                    if (mode != ClipboardMode.Off && link.state == LinkState.Connected) Tone.Live else Tone.Calm,
                    listOfNotNull(
                        HomeAction("Send clipboard now", link.unavailable, run = ::sendNow),
                        if (needsControl) HomeAction("Accessibility settings") { context.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } else null,
                    ),
                    when {
                        link.away -> "Pictures: $NEEDS_LOCAL"
                        needsControl -> "Automatic phone to PC needs Duet control turned on in Accessibility settings."
                        else -> null
                    },
                ),
                quick = listOf(Quick("Send clipboard", DuetIcons.clipboard, unavailable = link.unavailable, run = ::sendNow)),
            )
        }

    private fun sendNow() {
        sendClipboard(context, onlyIfChanged = false, manual = true).message?.let(host::feedback)
    }

    private fun mode() = ClipboardMode.of(host.settings.value(CLIPBOARD_MODE))

    private fun sendsToPc(manual: Boolean) = mode().sendsToPc(manual, bankingSafe)

    private companion object {
        const val SYNC = "clipboard.sync"
        const val SETTLE_MILLIS = 300L
        const val SEND_CLIPBOARD = "com.projectgraphite.duet.SEND_CLIPBOARD"
        const val MAX_IMAGE_SOURCE = 20 * 1024 * 1024
        const val MAX_IMAGE_BYTES = 1024 * 1024
        const val MAX_SHRINKS = 8
    }
}
