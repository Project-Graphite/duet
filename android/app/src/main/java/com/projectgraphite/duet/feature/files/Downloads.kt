package com.projectgraphite.duet.feature.files

import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import androidx.annotation.RequiresApi
import java.io.File
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream

data class SavedFile(val name: String, val uri: Uri?)

object Downloads {
    private const val FOLDER = "Duet"

    fun save(context: Context, name: String, mime: String, size: Long, input: InputStream): SavedFile {
        val safeName = name.substringAfterLast('/').substringAfterLast('\\').ifBlank { "file" }
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) saveToMediaStore(context, safeName, mime, size, input) else saveToFolder(safeName, size, input)
    }

    @RequiresApi(Build.VERSION_CODES.Q)
    private fun saveToMediaStore(context: Context, name: String, mime: String, size: Long, input: InputStream): SavedFile {
        val resolver = context.contentResolver
        val values = ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, name)
            put(MediaStore.Downloads.MIME_TYPE, mime)
            put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/" + FOLDER)
            put(MediaStore.Downloads.IS_PENDING, 1)
        }
        val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values) ?: throw IOException("Could not create $name in Downloads")
        try {
            resolver.openOutputStream(uri)!!.use { copyExactly(input, it, size) }
        } catch (error: IOException) {
            resolver.delete(uri, null, null)
            throw error
        }
        resolver.update(uri, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null)
        val savedName = resolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: name
        return SavedFile(savedName, uri)
    }

    @Suppress("DEPRECATION")
    private fun saveToFolder(name: String, size: Long, input: InputStream): SavedFile {
        val folder = File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), FOLDER).apply { mkdirs() }
        val stem = name.substringBeforeLast('.')
        val extension = name.substringAfterLast('.', "").let { if (it.isEmpty()) "" else ".$it" }
        val target = generateSequence(1) { it + 1 }.map { if (it == 1) File(folder, name) else File(folder, "$stem ($it)$extension") }.first { !it.exists() }
        try {
            target.outputStream().use { copyExactly(input, it, size) }
        } catch (error: IOException) {
            target.delete()
            throw error
        }
        return SavedFile(target.name, null)
    }

    fun copyExactly(input: InputStream, output: OutputStream, size: Long) {
        val buffer = ByteArray(64 * 1024)
        var remaining = size
        while (remaining > 0) {
            val read = input.read(buffer, 0, minOf(buffer.size.toLong(), remaining).toInt())
            if (read == -1) throw IOException("Connection closed with $remaining bytes left")
            output.write(buffer, 0, read)
            remaining -= read
        }
    }
}
