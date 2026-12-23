package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.Control
import com.projectgraphite.duet.core.protocol.decode
import kotlinx.serialization.json.JsonObject

class ScreenControl(private val control: Control?, private val asked: Boolean) {
    @Volatile private var began = false

    fun prepare() {
        val lent = control?.takeIf { asked } ?: return
        began = true
        lent.prepare()
    }

    suspend fun begin(): Boolean {
        val lent = control?.takeIf { asked } ?: return false
        began = true
        if (lent.begin()) return true
        lent.end()
        return false
    }

    fun handle(type: String, body: JsonObject) {
        val acting = control?.takeIf { asked && it.active.value } ?: return
        when (type) {
            "pointer" -> body.decode<PointerLine>().let { acting.pointer(it.action, it.x, it.y) }
            "scroll" -> body.decode<ScrollLine>().let { acting.scroll(it.x, it.y, it.dx, it.dy) }
            "key" -> body.decode<KeyLine>().let { acting.key(it.key) }
            "text" -> body.decode<TextLine>().let { acting.text(it.value) }
        }
    }

    fun end(): Boolean {
        if (!began) return false
        control?.end()
        return true
    }
}
