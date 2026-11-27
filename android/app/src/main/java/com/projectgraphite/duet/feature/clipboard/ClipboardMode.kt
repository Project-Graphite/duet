package com.projectgraphite.duet.feature.clipboard

import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull

enum class ClipboardMode(val value: String, val label: String) {
    Off("off", "Off"),
    PcToPhone("pcToPhone", "PC to phone"),
    PhoneToPc("phoneToPc", "Phone to PC"),
    Both("both", "Both ways");

    val toPhone: Boolean get() = this == PcToPhone || this == Both
    val toPc: Boolean get() = this == PhoneToPc || this == Both

    fun takesFromPc(manual: Boolean) = manual || toPhone

    fun sendsToPc(manual: Boolean) = manual || toPc

    companion object {
        fun of(value: JsonPrimitive): ClipboardMode = entries.firstOrNull { it.value == value.contentOrNull } ?: Both

        fun fromSync(sync: JsonPrimitive): JsonPrimitive? = sync.booleanOrNull?.let { JsonPrimitive(if (it) Both.value else Off.value) }
    }
}
