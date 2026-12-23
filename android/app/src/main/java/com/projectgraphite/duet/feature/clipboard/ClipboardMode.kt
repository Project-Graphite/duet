package com.projectgraphite.duet.feature.clipboard

import androidx.annotation.StringRes
import com.projectgraphite.duet.R
import com.projectgraphite.duet.feature.control.BANKING_SAFE
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.contentOrNull

const val CLIPBOARD_MODE = "clipboard.mode"

fun Map<String, JsonPrimitive>.phoneToPcIsManual() = this[BANKING_SAFE]?.booleanOrNull == true && this[CLIPBOARD_MODE]?.let(ClipboardMode::of)?.toPc == true

enum class ClipboardMode(val value: String, @StringRes val label: Int) {
    Off("off", R.string.clipboard_mode_off),
    PcToPhone("pcToPhone", R.string.clipboard_mode_pc_to_phone),
    PhoneToPc("phoneToPc", R.string.clipboard_mode_phone_to_pc),
    Both("both", R.string.clipboard_mode_both);

    val toPhone: Boolean get() = this == PcToPhone || this == Both
    val toPc: Boolean get() = this == PhoneToPc || this == Both

    @StringRes
    fun effectiveLabel(bankingSafe: Boolean) = when {
        !bankingSafe || !toPc -> label
        toPhone -> R.string.clipboard_mode_both_manual
        else -> R.string.clipboard_mode_phone_to_pc_manual
    }

    fun takesFromPc(manual: Boolean) = manual || toPhone

    fun sendsToPc(manual: Boolean, bankingSafe: Boolean = false) = manual || toPc && !bankingSafe

    companion object {
        fun of(value: JsonPrimitive): ClipboardMode = entries.firstOrNull { it.value == value.contentOrNull } ?: Both

        fun fromSync(sync: JsonPrimitive): JsonPrimitive? = sync.booleanOrNull?.let { JsonPrimitive(if (it) Both.value else Off.value) }
    }
}
