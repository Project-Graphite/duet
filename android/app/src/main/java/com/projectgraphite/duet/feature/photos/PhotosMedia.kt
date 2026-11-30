package com.projectgraphite.duet.feature.photos

import android.Manifest
import android.os.Build
import com.projectgraphite.duet.core.PageCursor

data class PhotoAccess(val images: Boolean, val videos: Boolean, val partial: Boolean) {
    val allowed: Boolean get() = images || videos
}

data class PagedPhoto(val added: Long, val id: Long, val photo: Photo)

fun photoPermissions(sdk: Int): List<String> = when {
    sdk >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE -> listOf(
        Manifest.permission.READ_MEDIA_IMAGES,
        Manifest.permission.READ_MEDIA_VIDEO,
        Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED,
    )
    sdk >= Build.VERSION_CODES.TIRAMISU -> listOf(
        Manifest.permission.READ_MEDIA_IMAGES,
        Manifest.permission.READ_MEDIA_VIDEO,
    )
    else -> listOf(Manifest.permission.READ_EXTERNAL_STORAGE)
}

fun photoAccess(sdk: Int, hasPermission: (String) -> Boolean): PhotoAccess = when {
    sdk >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE -> {
        val images = hasPermission(Manifest.permission.READ_MEDIA_IMAGES)
        val videos = hasPermission(Manifest.permission.READ_MEDIA_VIDEO)
        val selected = hasPermission(Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED)
        PhotoAccess(images || selected, videos || selected, selected && !images && !videos)
    }
    sdk >= Build.VERSION_CODES.TIRAMISU -> PhotoAccess(
        hasPermission(Manifest.permission.READ_MEDIA_IMAGES),
        hasPermission(Manifest.permission.READ_MEDIA_VIDEO),
        false,
    )
    else -> hasPermission(Manifest.permission.READ_EXTERNAL_STORAGE).let { PhotoAccess(it, it, false) }
}

fun imagePhoto(id: Long, dateTaken: Long, dateAdded: Long, width: Int, height: Int, mime: String, size: Long, path: String) = Photo(
    id = id.toString(),
    date = dateTaken.takeIf { it > 0 } ?: (dateAdded * 1000),
    width = width,
    height = height,
    mime = mime,
    size = size,
    screenshot = path.contains("Screenshots", ignoreCase = true),
    kind = PHOTO_KIND_IMAGE,
)

fun videoPhoto(id: Long, dateTaken: Long, dateAdded: Long, width: Int, height: Int, mime: String, size: Long, durationMs: Long) = Photo(
    id = id.toString(),
    date = dateTaken.takeIf { it > 0 } ?: (dateAdded * 1000),
    width = width,
    height = height,
    mime = mime,
    size = size,
    screenshot = false,
    kind = PHOTO_KIND_VIDEO,
    durationMs = durationMs.coerceAtLeast(0L),
)

fun mergePhotoPage(images: List<PagedPhoto>, videos: List<PagedPhoto>, limit: Int): Pair<List<Photo>, PageCursor?> {
    val merged = (images + videos).sortedWith(compareByDescending<PagedPhoto> { it.added }.thenByDescending { it.id })
    val page = merged.take(limit)
    val next = page.lastOrNull()?.takeIf { merged.size > limit }?.let { PageCursor(it.added, 0, it.id) }
    return page.map(PagedPhoto::photo) to next
}
