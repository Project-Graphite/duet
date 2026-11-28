package com.projectgraphite.duet.core

class PageCursor(val date: Long, val kind: Int, val id: Long) {
    override fun toString() = "$date:$kind:$id"

    fun before(date: Long, kind: Int, id: Long) = date < this.date || date == this.date && (kind > this.kind || kind == this.kind && id < this.id)

    companion object {
        fun parse(text: String): PageCursor? {
            val parts = text.split(':')
            if (parts.size != 3) return null
            val numbers = parts.map { it.toLongOrNull() ?: return null }
            return PageCursor(numbers[0], numbers[1].toInt(), numbers[2])
        }
    }
}