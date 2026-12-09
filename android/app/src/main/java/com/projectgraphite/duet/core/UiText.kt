package com.projectgraphite.duet.core

import android.content.Context
import androidx.annotation.StringRes
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.LocalContext
import com.projectgraphite.duet.R

data class UiText(@StringRes val id: Int, val args: List<Any> = emptyList()) {
    fun resolve(context: Context): String = context.getString(id, *args.map { if (it is UiText) it.resolve(context) else it }.toTypedArray())

    @Composable
    fun asString(): String = resolve(LocalContext.current)

    companion object {
        fun verbatim(text: String) = UiText(R.string.verbatim, listOf(text))
    }
}
