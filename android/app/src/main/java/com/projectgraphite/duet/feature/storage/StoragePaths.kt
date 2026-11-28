package com.projectgraphite.duet.feature.storage

import java.io.File

fun segments(path: String): List<String>? {
    if (path.length > MAX_PATH || path.any { it == '\\' || it == '\u0000' || it.isISOControl() }) return null
    val parts = path.split('/').filter(String::isNotEmpty)
    if (parts.any { it == "." || it == ".." || it.length > MAX_NAME }) return null
    if (parts.size >= 2 && parts[0].equals("Android", ignoreCase = true) && parts[1].lowercase() in PRIVATE) return null
    return parts
}

fun validName(name: String) = segments(name)?.size == 1 && !name.contains('/')

fun resolve(root: File, path: String): File? {
    val parts = segments(path) ?: return null
    val target = parts.fold(root) { folder, part -> File(folder, part) }
    val base = root.canonicalFile
    val canonical = target.canonicalFile
    return target.takeIf { canonical == base || canonical.path.startsWith(base.path + File.separator) }
}

fun recycled(recycle: File, name: String): File =
    generateSequence(0) { it + 1 }.map { index -> File(recycle, if (index == 0) name else "$name ($index)") }.first { !it.exists() }

fun protected(parts: List<String>) = parts.firstOrNull()?.equals("Android", ignoreCase = true) == true

fun inRecycle(parts: List<String>) = parts.size > 1 && parts.first() == RECYCLE

fun page(count: Int, cursor: String?, limit: Int): IntRange? {
    val start = cursor?.let { it.toIntOrNull() ?: return null } ?: 0
    if (start < 0 || start > count) return null
    return start until minOf(count, start + limit.coerceIn(1, MAX_PAGE))
}

const val RECYCLE = ".Duet recycle"
const val MAX_PAGE = 1_000
private val PRIVATE = setOf("data", "obb")
private const val MAX_PATH = 4_096
private const val MAX_NAME = 255
