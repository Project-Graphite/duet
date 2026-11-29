package com.projectgraphite.duet.feature.photos

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.NEEDS_LOCAL
import android.Manifest
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.ContentUris
import android.content.Intent
import android.content.pm.PackageManager
import android.database.ContentObserver
import android.database.Cursor
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.MediaStore
import android.util.Size
import androidx.core.app.NotificationCompat
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.Connection
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.refuse
import com.projectgraphite.duet.core.sendBytes
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.InputStream
import java.io.OutputStream
import java.util.UUID
import com.projectgraphite.duet.core.PageCursor

class PhotosFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val resolver = context.contentResolver
    private val notifications = FeatureNotifications(context, this)
    private val access = MutableStateFlow(allowed())
    private val asked = MutableStateFlow(false)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var newest = 0L

    override val module = Module("photos", "Photos", DuetIcons.image)
    override val messageTypes = setOf("photos", "photoDelete")
    override val connectionTypes = setOf("mediaGet")

    private val observer = object : ContentObserver(Handler(Looper.getMainLooper())) {
        override fun onChange(selfChange: Boolean) {
            scope?.launch { announceNewest() }
        }
    }


    override fun start(scope: CoroutineScope) {
        this.scope = scope
        resolver.registerContentObserver(IMAGES, true, observer)
        scope.launch { newest = latest()?.id?.toLong() ?: 0L }
    }

    override fun stop() {
        resolver.unregisterContentObserver(observer)
        scope = null
    }

    override fun refresh() {
        access.value = allowed()
    }

    override fun receive(type: String, body: JsonObject) {
        val linkScope = scope ?: return
        val away = host.connectedRoute.value == RouteKind.Relay
        if (!away && !allowed()) asked.value = true
        when (type) {
            "photos" -> {
                val request = body.decode<PhotosRequest>()
                if (away) {
                    host.post(PhotoList(request.request, emptyList(), error = "needs-local"))
                    return
                }
                val after = request.cursor?.let(PageCursor::parse)
                if (request.cursor != null && after == null) {
                    host.post(PhotoList(request.request, emptyList(), error = "invalid"))
                    return
                }
                linkScope.launch {
                    val (items, next) = if (allowed()) list(after, request.limit.coerceIn(1, MAX_LIMIT)) else emptyList<Photo>() to null
                    host.post(PhotoList(request.request, items, next?.toString()))
                }
            }
            "photoDelete" -> {
                val request = body.decode<PhotoDelete>()
                linkScope.launch { host.post(if (away) PhotoResult(request.request, false, "needs-local") else delete(request)) }
            }
        }
    }

    override fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit {
        val request = body.decode<MediaGet>()
        return { send(it, request) }
    }

    override val home: Flow<FeatureHome> = combine(host.status, access, asked) { link, allowed, wanted ->
        FeatureHome(
            card = FeatureCard(
                "Photos",
                when {
                    link.away -> NEEDS_LOCAL
                    !allowed -> "Needs access"
                    partial() -> "Selected photos only"
                    link.state != LinkState.Connected -> "Not connected"
                    else -> "Shared with your PC"
                },
                if (allowed && link.state == LinkState.Connected && !link.away) Tone.Live else Tone.Calm,
                detail = "Your PC shows recent photos and screenshots and can save or delete them. Photos stay on this phone until your PC asks for one.".takeUnless { link.away },
            ),
            needs = listOf(Need("Photos", "Lets your PC show this phone's recent photos and screenshots.", PERMISSIONS, onFirstUse = true, wanted = wanted && !allowed)),
        )
    }

    private fun allowed() = PERMISSIONS.any { context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED } || partial()

    private fun partial() = Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE &&
        context.checkSelfPermission(Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED) == PackageManager.PERMISSION_GRANTED &&
        context.checkSelfPermission(Manifest.permission.READ_MEDIA_IMAGES) != PackageManager.PERMISSION_GRANTED

    private fun list(after: PageCursor?, limit: Int): Pair<List<Photo>, PageCursor?> {
        val added = MediaStore.Images.Media.DATE_ADDED
        val id = MediaStore.Images.Media._ID
        val selection = after?.let { "$added < ? OR ($added = ? AND $id < ?)" }
        val args = after?.let { arrayOf(it.date.toString(), it.date.toString(), it.id.toString()) }
        return resolver.query(IMAGES, COLUMNS, selection, args, "$added DESC, $id DESC")?.use { cursor ->
            val items = mutableListOf<Photo>()
            var last: PageCursor? = null
            while (items.size < limit && cursor.moveToNext()) {
                items += photo(cursor)
                last = PageCursor(cursor.getLong(2), 0, cursor.getLong(0))
            }
            items to last.takeIf { cursor.moveToNext() }
        } ?: (emptyList<Photo>() to null)
    }

    private fun latest() = list(null, 1).first.firstOrNull()

    private fun announceNewest() {
        if (host.connectedRoute.value == RouteKind.Relay) return
        if (!allowed() || host.status.value.state != LinkState.Connected) return
        val photo = latest() ?: return
        val id = photo.id.toLong()
        if (id <= newest) return
        newest = id
        host.post(PhotoNew(photo.id, photo.screenshot))
    }

    private fun photo(cursor: Cursor): Photo {
        val path = cursor.getString(6).orEmpty()
        return Photo(
            id = cursor.getLong(0).toString(),
            date = cursor.getLong(1).takeIf { it > 0 } ?: cursor.getLong(2) * 1000,
            width = cursor.getInt(3),
            height = cursor.getInt(4),
            mime = cursor.getString(5).orEmpty(),
            size = cursor.getLong(7),
            screenshot = path.contains("Screenshots", ignoreCase = true),
        )
    }

    private fun delete(request: PhotoDelete): PhotoResult {
        val id = request.id.toLongOrNull() ?: return PhotoResult(request.request, false, "invalid")
        if (!allowed()) return PhotoResult(request.request, false, "no-access")
        val uri = ContentUris.withAppendedId(IMAGES, id)
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R) return PhotoResult(request.request, false, "unsupported")
        notifications.show(
            id.toInt(),
            NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Photos))
                .setSmallIcon(R.drawable.ic_stat_duet)
                .setContentTitle("Your PC wants to delete a photo")
                .setContentText("Tap to review it.")
                .setContentIntent(MediaStore.createDeleteRequest(resolver, listOf(uri)))
                .setAutoCancel(true)
                .build(),
        )
        return PhotoResult(request.request, true, confirm = true)
    }

    private fun send(connection: Connection, request: MediaGet) {
        val id = request.id.toLongOrNull()
        when {
            id == null -> connection.refuse("invalid")
            request.variant == "mms" -> mms(connection, id)
            !allowed() -> connection.refuse("no-access")
            request.variant == "thumb" -> thumbnail(ContentUris.withAppendedId(IMAGES, id))?.let { connection.sendBytes("image/jpeg", it.size.toLong(), ByteArrayInputStream(it)) } ?: connection.refuse("gone")
            request.variant == "full" -> full(connection, ContentUris.withAppendedId(IMAGES, id))
            else -> connection.refuse("invalid")
        }
    }

    private fun full(connection: Connection, uri: Uri) {
        val descriptor = runCatching { resolver.openAssetFileDescriptor(uri, "r") }.getOrNull() ?: return connection.refuse("gone")
        val size = descriptor.length.takeIf { it in 1..MAX_FULL_BYTES } ?: return connection.refuse("too-large").also { descriptor.close() }
        connection.sendBytes(resolver.getType(uri) ?: "image/jpeg", size, descriptor.createInputStream())
    }

    private fun mms(connection: Connection, id: Long) {
        if (context.checkSelfPermission(Manifest.permission.READ_SMS) != PackageManager.PERMISSION_GRANTED) return connection.refuse("no-access")
        val uri = Uri.parse("content://mms/part/$id")
        val mime = resolver.query(uri, arrayOf("ct"), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: return connection.refuse("gone")
        if (!mime.startsWith("image/")) return connection.refuse("invalid")
        val spool = File(context.cacheDir, "mms-${UUID.randomUUID()}.part")
        try {
            val size = resolver.openInputStream(uri)?.use { input -> spool.outputStream().use { copyAtMost(input, it, MAX_FULL_BYTES) } } ?: return connection.refuse("gone")
            if (size < 0) return connection.refuse("too-large")
            connection.sendBytes(mime, size, spool.inputStream())
        } finally {
            spool.delete()
        }
    }

    private fun copyAtMost(input: InputStream, output: OutputStream, cap: Long): Long {
        val buffer = ByteArray(64 * 1024)
        var total = 0L
        while (true) {
            val read = input.read(buffer)
            if (read == -1) return total
            total += read
            if (total > cap) return -1
            output.write(buffer, 0, read)
        }
    }

    private fun thumbnail(uri: Uri): ByteArray? {
        val bitmap = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            runCatching { resolver.loadThumbnail(uri, Size(THUMB_PIXELS, THUMB_PIXELS), null) }.getOrNull()
        } else {
            val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            resolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, bounds) }
            val sample = generateSequence(1) { it * 2 }.first { maxOf(bounds.outWidth, bounds.outHeight) / it <= THUMB_PIXELS * 2 }
            resolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, BitmapFactory.Options().apply { inSampleSize = sample }) }
        } ?: return null
        return generateSequence(THUMB_QUALITY) { it - 15 }.takeWhile { it > 20 }
            .map { quality -> ByteArrayOutputStream().also { bitmap.compress(Bitmap.CompressFormat.JPEG, quality, it) }.toByteArray() }
            .firstOrNull { it.size <= MAX_THUMB_BYTES }
    }

    private companion object {
        val IMAGES: Uri = MediaStore.Images.Media.EXTERNAL_CONTENT_URI
        val COLUMNS = arrayOf(
            MediaStore.Images.Media._ID, MediaStore.Images.Media.DATE_TAKEN, MediaStore.Images.Media.DATE_ADDED, MediaStore.Images.Media.WIDTH,
            MediaStore.Images.Media.HEIGHT, MediaStore.Images.Media.MIME_TYPE, if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) MediaStore.Images.Media.RELATIVE_PATH else @Suppress("DEPRECATION") MediaStore.Images.Media.DATA, MediaStore.Images.Media.SIZE,
        )
        val PERMISSIONS = when {
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE -> listOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED)
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU -> listOf(Manifest.permission.READ_MEDIA_IMAGES)
            else -> listOf(Manifest.permission.READ_EXTERNAL_STORAGE)
        }
        const val MAX_LIMIT = 200
        const val THUMB_PIXELS = 256
        const val THUMB_QUALITY = 85
        const val MAX_THUMB_BYTES = 256 * 1024
        const val MAX_FULL_BYTES = 64L * 1024 * 1024
    }
}
