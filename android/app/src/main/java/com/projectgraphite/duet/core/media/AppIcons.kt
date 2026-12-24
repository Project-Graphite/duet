package com.projectgraphite.duet.core.media

import android.content.Context
import android.graphics.Bitmap
import android.util.Base64
import androidx.core.graphics.drawable.toBitmap
import java.io.ByteArrayOutputStream

fun Context.appIcon(packageName: String): String? {
    val bitmap = runCatching { packageManager.getApplicationIcon(packageName).toBitmap(ICON_PIXELS, ICON_PIXELS) }.getOrNull() ?: return null
    val png = ByteArrayOutputStream().also { bitmap.compress(Bitmap.CompressFormat.PNG, 100, it) }.toByteArray()
    return png.takeIf { it.size <= MAX_ICON_BYTES }?.let { Base64.encodeToString(it, Base64.NO_WRAP) }
}

private const val ICON_PIXELS = 96
private const val MAX_ICON_BYTES = 32 * 1024
