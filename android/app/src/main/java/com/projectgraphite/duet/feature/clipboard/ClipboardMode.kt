package com.projectgraphite.duet.feature.clipboard

import com.projectgraphite.duet.feature.control.BANKING_SAFE
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull

const val CLIPBOARD_MODE = "clipboard.mode"
const val MANUAL_CLIPBOARD_NOTE = "Phone to PC is manual while Safe for banking apps is on: select text and choose Copy to PC, or use Send clipboard."

fun Map<String, JsonPrimitive>.phoneToPcIsManual() = this[BANKING_SAFE]?.booleanOrNull == true && this[CLIPBOARD_MODE]?.let(ClipboardMode::of)?.toPc == true

enum class ClipboardMode(val value: String, val label: String) {
    Off("off", "Off"),
    PcToPhone("pcToPhone", "PC to phone"),
    PhoneToPc("phoneToPc", "Phone to PC"),
    Both("both", "Both ways");

    val toPhone: Boolean get() = this == PcToPhone || this == Both
    val toPc: Boolean get() = this == PhoneToPc || this == Both

    fun takesFromPc(manual: Boolean) = manual || toPhone

    fun sendsToPc(manual: Boolean, bankingSafe: Boolean = false) = manual || toPc && !bankingSafe

    companion object {
        fun of(value: JsonPrimitive): ClipboardMode = entries.firstOrNull { it.value == value.contentOrNull } ?: Both

        fun fromSync(sync: JsonPrimitive): JsonPrimitive? = sync.booleanOrNull?.let { JsonPrimitive(if (it) Both.value else Off.value) }
    }
}
