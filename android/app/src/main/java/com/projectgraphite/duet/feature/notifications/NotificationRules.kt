package com.projectgraphite.duet.feature.notifications

fun inQuietHours(minuteOfDay: Int, fromHour: Int, toHour: Int): Boolean {
    val from = fromHour * 60
    val to = toHour * 60
    return when {
        from == to -> false
        from < to -> minuteOfDay in from until to
        else -> minuteOfDay >= from || minuteOfDay < to
    }
}

fun parseKeywords(raw: String): List<String> =
    raw.split(',', '\n', ';').map { it.trim() }.filter { it.isNotEmpty() }.distinctBy { it.lowercase() }.take(MAX_KEYWORDS).map { it.take(MAX_KEYWORD_LENGTH) }

fun mentionsKeyword(keywords: List<String>, title: String, text: String) =
    keywords.any { title.contains(it, ignoreCase = true) || text.contains(it, ignoreCase = true) }

const val MAX_KEYWORDS = 50
const val MAX_KEYWORD_LENGTH = 60
