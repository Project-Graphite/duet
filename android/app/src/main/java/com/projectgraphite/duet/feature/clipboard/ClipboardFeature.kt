package com.projectgraphite.duet.feature.clipboard

import android.app.PendingIntent
import android.content.ClipData
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.util.Base64
import androidx.annotation.StringRes
import androidx.core.content.FileProvider
import androidx.core.content.IntentCompat
import androidx.core.graphics.scale
import com.projectgraphite.duet.core.BANKING_SAFE
import com.projectgraphite.duet.core.CLIPBOARD_MODE
import com.projectgraphite.duet.core.ClipboardMode
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.InputStream
import android.content.ClipDescription
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.os.Handler
import android.os.Looper
import android.os.PersistableBundle
import android.provider.Settings
import com.projectgraphite.duet.R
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
import com.projectgraphite.duet.core.Shortcut
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.link.fitsOnOneLine
import com.projectgraphite.duet.core.pick
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.replacing
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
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

enum class ClipboardSend(@StringRes val message: Int?) {
    Sent(R.string.clipboard_sent),
    Unchanged(null),
    Preparing(null),
    Empty(R.string.clipboard_empty),
    Off(R.string.clipboard_sync_off),
    NotConnected(R.string.clipboard_not_connected_to_pc),
    TooLarge(R.string.clipboard_too_large),
}

internal fun sampleSize(width: Int, height: Int) = generateSequence(1) { it * 2 }.first { (width / it).toLong() * (height / it) <= MAX_DECODED_PIXELS }

private const val MAX_DECODED_PIXELS = 6_000_000L

class ClipboardFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val mainHandler = Handler(Looper.getMainLooper())
    private val images = Dispatchers.Default.limitedParallelism(1)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var lastText: Pair<String, Boolean>? = null
    @Volatile private var lastImage: Pair<Int, Boolean>? = null
    private val bankingSafe get() = host.settings.isOn(BANKING_SAFE)

    override val messageTypes = setOf("clipboard", "clipboardImage")
    override val actions = setOf(SEND_CLIPBOARD)
    override val module = Module("clipboard", context.getString(R.string.clipboard_title))

    override val settings = ClipboardMode.entries.map { choice(it.value, context.getString(it.label)) }.let { choices ->
        listOf(pick(CLIPBOARD_MODE, context.getString(R.string.clipboard_sync), choices[ClipboardMode.Both.ordinal], *choices.toTypedArray()).replacing(SYNC, ClipboardMode::fromSync))
    }

    override val quickActions = listOf(
        QuickAction("clipboard", context.getString(R.string.clipboard_send), activity = ClipboardSendActivity::class.java) {
            PendingIntent.getActivity(it, 0, Intent(it, ClipboardSendActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        },
    )

    override val shortcuts = listOf(Shortcut("clipboard", context.getString(R.string.clipboard_send), SEND_CLIPBOARD))

    override fun receive(type: String, body: JsonObject) {
        if (type == "clipboardImage") {
            receiveImage(body.decode())
            return
        }
        val clipboard = body.decode<Clipboard>()
        if (!mode().takesFromPc(clipboard.manual)) return
        lastText = clipboard.text to clipboard.isPrivate
        mainHandler.post { place(ClipData.newPlainText("Duet", clipboard.text), clipboard.isPrivate) }
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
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
                        sendClip(clip, context, onlyIfChanged = !manual, manual = manual)
                    }
                }
            }
        }
    }

    override fun stop() {
        scope = null
    }

    override fun perform(intent: Intent) {
        sendClipboard(context, onlyIfChanged = false, manual = true).message?.let(::say)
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
        val isPrivate = clip.isPrivateClip()
        return when {
            image != null -> sendImage(image, onlyIfChanged, manual, isPrivate)
            text.isNullOrEmpty() -> ClipboardSend.Empty
            onlyIfChanged && lastText == (text to isPrivate) -> ClipboardSend.Unchanged
            else -> send(text, manual, isPrivate)
        }
    }

    private fun sendImage(image: Uri, onlyIfChanged: Boolean, manual: Boolean, isPrivate: Boolean): ClipboardSend {
        if (!sendsToPc(manual) || !manual && host.savingData) return ClipboardSend.Off
        val linkScope = scope ?: return ClipboardSend.NotConnected
        val source = runCatching { context.contentResolver.openInputStream(image) }.getOrNull() ?: return ClipboardSend.Empty
        linkScope.launch(images) {
            val sent = sendImage(source, onlyIfChanged, manual, isPrivate)
            if (manual) sent.message?.let(::say)
        }
        return ClipboardSend.Preparing
    }

    private fun sendImage(source: InputStream, onlyIfChanged: Boolean, manual: Boolean, isPrivate: Boolean): ClipboardSend {
        val bytes = runCatching { source.use { it.readBytes() } }.getOrNull()?.takeIf { it.size <= MAX_IMAGE_SOURCE } ?: return ClipboardSend.Empty
        val key = bytes.contentHashCode() to isPrivate
        if (onlyIfChanged && key == lastImage) return ClipboardSend.Unchanged
        val options = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options)
        options.inSampleSize = sampleSize(options.outWidth, options.outHeight)
        options.inJustDecodeBounds = false
        val bitmap = BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options) ?: return ClipboardSend.Empty
        val line = generateSequence(bitmap) { it.scale((it.width * 3 / 4).coerceAtLeast(1), (it.height * 3 / 4).coerceAtLeast(1)) }
            .take(MAX_SHRINKS)
            .map { scaled -> DuetJson.encodeToString(ClipboardImage(Base64.encodeToString(ByteArrayOutputStream().also { scaled.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray(), Base64.NO_WRAP), manual, isPrivate)) }
            .firstOrNull(::fitsOnOneLine) ?: return ClipboardSend.TooLarge
        if (!host.send(line)) return ClipboardSend.NotConnected
        lastImage = key
        return ClipboardSend.Sent
    }

    private fun receiveImage(image: ClipboardImage) {
        if (!mode().takesFromPc(image.manual)) return
        val bytes = runCatching { Base64.decode(image.png, Base64.NO_WRAP) }.getOrNull()?.takeIf { it.size <= MAX_IMAGE_BYTES } ?: return
        val folder = File(context.cacheDir, "clipboard").apply { mkdirs() }
        val file = File(folder, "clip-${System.currentTimeMillis()}.png")
        folder.listFiles().orEmpty().forEach(File::delete)
        file.writeBytes(bytes)
        lastImage = bytes.contentHashCode() to image.isPrivate
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.clips", file)
        mainHandler.post { place(ClipData.newUri(context.contentResolver, "Duet", uri), image.isPrivate) }
    }

    private fun place(clip: ClipData, isPrivate: Boolean) {
        clip.description.extras = PersistableBundle().apply {
            putBoolean(ClipDescription.EXTRA_IS_REMOTE_DEVICE, true)
            if (isPrivate) putBoolean(ClipDescription.EXTRA_IS_SENSITIVE, true)
        }
        context.getSystemService(ClipboardManager::class.java).setPrimaryClip(clip)
    }

    private fun send(text: String, manual: Boolean, isPrivate: Boolean): ClipboardSend {
        if (!sendsToPc(manual)) return ClipboardSend.Off
        val line = DuetJson.encodeToString(Clipboard(text, manual, isPrivate))
        if (!fitsOnOneLine(line)) return ClipboardSend.TooLarge
        if (!host.send(line)) return ClipboardSend.NotConnected
        lastText = text to isPrivate
        return ClipboardSend.Sent
    }

    fun copyToPc(text: String, isPrivate: Boolean) {
        send(text, manual = true, isPrivate = isPrivate).takeIf { it != ClipboardSend.Sent }?.message?.let(::say)
    }

    override fun share(context: Context, intent: Intent): Boolean {
        val isPrivate = intent.hasPrivateClip()
        if (isPrivate && intent.action == Intent.ACTION_SEND &&
            (intent.type?.startsWith("image/") == true || intent.clipData?.description?.hasMimeType("image/*") == true)
        ) {
            val uri = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java)
                ?: intent.clipData?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.uri
            (uri?.let { sendImage(it, onlyIfChanged = false, manual = true, isPrivate = true) } ?: ClipboardSend.Empty).message?.let(::say)
            return true
        }
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()
            ?: intent.clipData?.takeIf { isPrivate && it.itemCount > 0 }?.getItemAt(0)?.text?.toString()
            ?: return false
        send(text, manual = true, isPrivate = isPrivate).message?.let(::say)
        return true
    }

    override val home: Flow<FeatureHome> =
        combine(host.status, host.settings.values.map { mode() }.distinctUntilChanged(), host.settings.on(BANKING_SAFE), flow { emitAll(host.control?.active ?: flowOf(false)) }) { link, mode, safe, watching ->
            val needsControl = mode.toPc && !safe && !watching
            FeatureHome(
                card = FeatureCard(
                    context.getString(R.string.clipboard_title),
                    context.getString(if (link.state == LinkState.Connected) mode.effectiveLabel(safe) else R.string.clipboard_not_connected),
                    if (mode != ClipboardMode.Off && link.state == LinkState.Connected) Tone.Live else Tone.Calm,
                    listOfNotNull(
                        HomeAction(context.getString(R.string.clipboard_send), link.unavailable?.resolve(context), run = ::sendNow),
                        if (needsControl) HomeAction(context.getString(R.string.clipboard_accessibility_settings)) { context.startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) } else null,
                    ),
                    context.getString(R.string.clipboard_needs_control).takeIf { needsControl },
                ),
                quick = listOf(Quick(context.getString(R.string.quick_clipboard), context.getString(R.string.clipboard_send), DuetIcons.clipboard, unavailable = link.unavailable?.resolve(context), run = ::sendNow)),
            )
        }

    private fun sendNow() {
        sendClipboard(context, onlyIfChanged = false, manual = true).message?.let(::say)
    }

    private fun say(@StringRes message: Int) = host.feedback(context.getString(message))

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

internal fun Intent.hasPrivateClip() = getBooleanExtra(ClipDescription.EXTRA_IS_SENSITIVE, false) || clipData.isPrivateClip()

private fun ClipData?.isPrivateClip() = this?.description?.extras?.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE) == true
