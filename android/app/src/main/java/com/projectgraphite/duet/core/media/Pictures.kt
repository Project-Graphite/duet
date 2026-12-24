package com.projectgraphite.duet.core.media

import android.graphics.BitmapFactory
import android.util.Base64
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap

fun pictureFrom(base64: String): ImageBitmap? {
    val bytes = try {
        Base64.decode(base64, Base64.NO_WRAP)
    } catch (_: IllegalArgumentException) {
        return null
    }
    return BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
}
