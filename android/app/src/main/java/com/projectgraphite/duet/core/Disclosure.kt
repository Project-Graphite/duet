package com.projectgraphite.duet.core

import android.content.Context
import com.projectgraphite.duet.core.link.Stream
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update

class Disclosure(private val context: Context, preferences: AppPreferences) {
    private val agreement = preferences.flag("disclosureAgreed", false)
    private val _waiting = MutableStateFlow(0)
    val waiting: StateFlow<Int> = _waiting.asStateFlow()
    val agreed: StateFlow<Boolean> = agreement.state

    fun agree() {
        agreement.commit(true)
        DuetNotifications.cancelDisclosure(context)
    }

    suspend fun await(stream: Stream) {
        if (agreed.value) return
        stream.pending("permission")
        _waiting.update { it + 1 }
        DuetNotifications.showDisclosure(context)
        try {
            agreed.first { it }
        } finally {
            _waiting.update { it - 1 }
            if (_waiting.value == 0) DuetNotifications.cancelDisclosure(context)
        }
    }
}
