package com.projectgraphite.duet.ui

import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

fun arranged(available: List<String>, order: List<String>, hidden: Set<String>): List<String> =
    (order.filter { it in available } + available.filter { it !in order }).filter { it !in hidden }

fun moved(order: List<String>, id: String, by: Int): List<String> {
    val from = order.indexOf(id)
    val to = from + by
    if (from < 0 || to !in order.indices) return order
    return order.toMutableList().apply { add(to, removeAt(from)) }
}

class DashboardLayout(context: Context) {
    private val prefs = context.getSharedPreferences("ui", Context.MODE_PRIVATE)
    private val _order = MutableStateFlow(prefs.getString(ORDER, null)?.split(',')?.filter(String::isNotEmpty).orEmpty())
    private val _hidden = MutableStateFlow(prefs.getStringSet(HIDDEN, emptySet()).orEmpty())
    val order: StateFlow<List<String>> = _order.asStateFlow()
    val hidden: StateFlow<Set<String>> = _hidden.asStateFlow()

    fun reorder(next: List<String>) {
        _order.value = next
        prefs.edit { putString(ORDER, next.joinToString(",")) }
    }

    fun show(id: String, shown: Boolean) {
        val next = if (shown) _hidden.value - id else _hidden.value + id
        _hidden.value = next
        prefs.edit { putStringSet(HIDDEN, next) }
    }

    private companion object {
        const val ORDER = "dashboard.widgets"
        const val HIDDEN = "dashboard.widgetsHidden"
    }
}
