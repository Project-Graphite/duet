package com.projectgraphite.duet.feature.photos

import android.Manifest
import android.content.ContentUris
import android.content.pm.PackageManager
import android.database.ContentObserver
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
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.PageCursor
import com.projectgraphite.duet.core.PopupKind
import com.projectgraphite.duet.core.Popups
import com.projectgraphite.duet.core.RouteKind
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

class PhotosFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val resolver = context.contentResolver
    private val notifications = FeatureNotifications(context, this)
    private val access = MutableStateFlow(currentAccess())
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
        resolver.registerContentObserver(VIDEOS, true, observer)
        scope.launch { newest = latest()?.id?.toLong() ?: 0L }
    }

    override fun stop() {
        resolver.unregisterContentObserver(observer)
        scope = null
    }

    override fun refresh() {
        access.value = currentAccess()
    }

    override fun receive(type: String, body: JsonObject) {
        val linkScope = scope ?: return
        val away = host.connectedRoute.value == RouteKind.Relay
        val state = currentAccess()
        if (!away && !state.allowed) asked.value = true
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
                    val (items, next) = if (state.allowed) list(state, after, request.limit.coerceIn(1, MAX_LIMIT)) else emptyList<Photo>() to null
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

    override val home: Flow<FeatureHome> = combine(host.status, access, asked) { link, state, wanted ->
        FeatureHome(
            card = FeatureCard(
                "Photos",
                when {
                    link.away -> NEEDS_LOCAL
                    !state.allowed -> "Needs access"
                    state.partial -> "Selected photos and videos only"
                    link.state != LinkState.Connected -> "Not connected"
                    else -> "Shared with your PC"
                },
                if (state.allowed && link.state == LinkState.Connected && !link.away) Tone.Live else Tone.Calm,
                detail = "Your PC shows recent photos, videos and screenshots and can save or delete them. They stay on this phone until your PC asks for one.".takeUnless { link.away },
            ),
            needs = listOf(
                Need(
                    "Photos",
                    "Lets your PC show this phone's recent photos, videos and screenshots.",
                    PERMISSIONS,
                    onFirstUse = true,
                    wanted = wanted && !state.allowed,
                ),
            ),
        )
    }

    private fun currentAccess() = photoAccess(Build.VERSION.SDK_INT) {
        context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED
    }

    private fun list(state: PhotoAccess, after: PageCursor?, limit: Int): Pair<List<Photo>, PageCursor?> {
        val selection = after?.let { "${MediaStore.MediaColumns.DATE_ADDED} < ? OR (${MediaStore.MediaColumns.DATE_ADDED} = ? AND ${MediaStore.MediaColumns._ID} < ?)" }
        val args = after?.let { arrayOf(it.date.toString(), it.date.toString(), it.id.toString()) }
        val max = limit + 1
        val images = if (state.images) queryImages(selection, args, max) else emptyList()
        val videos = if (state.videos) queryVideos(selection, args, max) else emptyList()
        return mergePhotoPage(images, videos, limit)
    }

    private fun queryImages(selection: String?, args: Array<String>?, max: Int): List<PagedPhoto> =
        resolver.query(IMAGES, IMAGE_COLUMNS, selection, args, SORT_ORDER)?.use { cursor ->
            val items = mutableListOf<PagedPhoto>()
            while (items.size < max && cursor.moveToNext()) {
                val id = cursor.getLong(0)
                val added = cursor.getLong(2)
                items += PagedPhoto(
                    added,
                    id,
                    imagePhoto(id, cursor.getLong(1), added, cursor.getInt(3), cursor.getInt(4), cursor.getString(5).orEmpty(), cursor.getLong(6), cursor.getString(7).orEmpty()),
                )
            }
            items
        }.orEmpty()

    private fun queryVideos(selection: String?, args: Array<String>?, max: Int): List<PagedPhoto> =
        resolver.query(VIDEOS, VIDEO_COLUMNS, selection, args, SORT_ORDER)?.use { cursor ->
            val items = mutableListOf<PagedPhoto>()
            while (items.size < max && cursor.moveToNext()) {
                val id = cursor.getLong(0)
                val added = cursor.getLong(2)
                items += PagedPhoto(
                    added,
                    id,
                    videoPhoto(id, cursor.getLong(1), added, cursor.getInt(3), cursor.getInt(4), cursor.getString(5).orEmpty(), cursor.getLong(6), cursor.getLong(7)),
                )
            }
            items
        }.orEmpty()

    private fun latest(): Photo? {
        val state = currentAccess()
        return if (state.allowed) list(state, null, 1).first.firstOrNull() else null
    }

    private fun announceNewest() {
        if (host.connectedRoute.value == RouteKind.Relay) return
        if (host.status.value.state != LinkState.Connected) return
        val photo = latest() ?: return
        val id = photo.id.toLong()
        if (id <= newest) return
        newest = id
        host.post(PhotoNew(photo.id, photo.screenshot, photo.kind, photo.durationMs))
    }

    private class MediaTarget(val id: Long, val uri: Uri, val video: Boolean)

    private fun findMedia(state: PhotoAccess, id: Long): MediaTarget? {
        if (state.images) {
            val uri = ContentUris.withAppendedId(IMAGES, id)
            if (exists(uri)) return MediaTarget(id, uri, false)
        }
        if (state.videos) {
            val uri = ContentUris.withAppendedId(VIDEOS, id)
            if (exists(uri)) return MediaTarget(id, uri, true)
        }
        return null
    }

    private fun exists(uri: Uri) =
        resolver.query(uri, arrayOf(MediaStore.MediaColumns._ID), null, null, null)?.use { it.moveToFirst() } == true

    private fun delete(request: PhotoDelete): PhotoResult {
        val id = request.id.toLongOrNull() ?: return PhotoResult(request.request, false, "invalid")
        val state = currentAccess()
        if (!state.allowed) return PhotoResult(request.request, false, "no-access")
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R) return PhotoResult(request.request, false, "unsupported")
        val target = findMedia(state, id) ?: return PhotoResult(request.request, false, "gone")
        notifications.show(
            id.toInt(),
            NotificationCompat.Builder(context, Popups.channel(context, PopupKind.Photos))
                .setSmallIcon(R.drawable.ic_stat_duet)
                .setContentTitle(if (target.video) "Your PC wants to delete a video" else "Your PC wants to delete a photo")
                .setContentText("Tap to review it.")
                .setContentIntent(MediaStore.createDeleteRequest(resolver, listOf(target.uri)))
                .setAutoCancel(true)
                .build(),
        )
        return PhotoResult(request.request, true, confirm = true)
    }

    private fun send(connection: Connection, request: MediaGet) {
        val id = request.id.toLongOrNull() ?: return connection.refuse("invalid")
        if (request.variant == "mms") return mms(connection, id)
        val state = currentAccess()
        if (!state.allowed) return connection.refuse("no-access")
        when (request.variant) {
            "thumb" -> {
                val target = findMedia(state, id) ?: return connection.refuse("gone")
                thumbnail(target)?.let { connection.sendBytes("image/jpeg", it.size.toLong(), ByteArrayInputStream(it)) } ?: connection.refuse("gone")
            }
            "full" -> {
                val target = findMedia(state, id) ?: return connection.refuse("gone")
                full(connection, target)
            }
            else -> connection.refuse("invalid")
        }
    }

    private fun full(connection: Connection, target: MediaTarget) {
        val descriptor = runCatching { resolver.openAssetFileDescriptor(target.uri, "r") }.getOrNull() ?: return connection.refuse("gone")
        val cap = if (target.video) MAX_VIDEO_BYTES else MAX_FULL_BYTES
        val size = descriptor.length.takeIf { it in 1..cap } ?: return connection.refuse("too-large").also { descriptor.close() }
        connection.sendBytes(resolver.getType(target.uri) ?: if (target.video) "video/mp4" else "image/jpeg", size, descriptor.createInputStream())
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

    private fun thumbnail(target: MediaTarget): ByteArray? {
        val bitmap = when {
            Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q ->
                runCatching { resolver.loadThumbnail(target.uri, Size(THUMB_PIXELS, THUMB_PIXELS), null) }.getOrNull()
            target.video -> @Suppress("DEPRECATION") runCatching {
                MediaStore.Video.Thumbnails.getThumbnail(resolver, target.id, MediaStore.Video.Thumbnails.MINI_KIND, null)
            }.getOrNull()
            else -> {
                val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                resolver.openInputStream(target.uri)?.use { BitmapFactory.decodeStream(it, null, bounds) }
                val sample = generateSequence(1) { it * 2 }.first { maxOf(bounds.outWidth, bounds.outHeight) / it <= THUMB_PIXELS * 2 }
                resolver.openInputStream(target.uri)?.use { BitmapFactory.decodeStream(it, null, BitmapFactory.Options().apply { inSampleSize = sample }) }
            }
        } ?: return null
        return generateSequence(THUMB_QUALITY) { it - 15 }.takeWhile { it > 20 }
            .map { quality -> ByteArrayOutputStream().also { bitmap.compress(Bitmap.CompressFormat.JPEG, quality, it) }.toByteArray() }
            .firstOrNull { it.size <= MAX_THUMB_BYTES }
    }

    private companion object {
        val IMAGES: Uri = MediaStore.Images.Media.EXTERNAL_CONTENT_URI
        val VIDEOS: Uri = MediaStore.Video.Media.EXTERNAL_CONTENT_URI
        val IMAGE_COLUMNS = arrayOf(
            MediaStore.Images.Media._ID, MediaStore.Images.Media.DATE_TAKEN, MediaStore.Images.Media.DATE_ADDED, MediaStore.Images.Media.WIDTH,
            MediaStore.Images.Media.HEIGHT, MediaStore.Images.Media.MIME_TYPE, MediaStore.Images.Media.SIZE,
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) MediaStore.Images.Media.RELATIVE_PATH else @Suppress("DEPRECATION") MediaStore.Images.Media.DATA,
        )
        val VIDEO_COLUMNS = arrayOf(
            MediaStore.Video.Media._ID, MediaStore.Video.Media.DATE_TAKEN, MediaStore.Video.Media.DATE_ADDED, MediaStore.Video.Media.WIDTH,
            MediaStore.Video.Media.HEIGHT, MediaStore.Video.Media.MIME_TYPE, MediaStore.Video.Media.SIZE, MediaStore.Video.Media.DURATION,
        )
        val SORT_ORDER = "${MediaStore.MediaColumns.DATE_ADDED} DESC, ${MediaStore.MediaColumns._ID} DESC"
        val PERMISSIONS = photoPermissions(Build.VERSION.SDK_INT)
        const val MAX_LIMIT = 200
        const val THUMB_PIXELS = 256
        const val THUMB_QUALITY = 85
        const val MAX_THUMB_BYTES = 256 * 1024
        const val MAX_FULL_BYTES = 64L * 1024 * 1024
        const val MAX_VIDEO_BYTES = 4L * 1024 * 1024 * 1024
    }
}
