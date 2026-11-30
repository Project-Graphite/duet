package com.projectgraphite.duet.feature.grants

import com.projectgraphite.duet.feature.screen.WirelessDebuggingController
import com.projectgraphite.duet.feature.screen.WirelessResult
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

class LegacyWireless(private val owner: WirelessDebuggingController) {
    @Volatile private var offLater: Job? = null

    suspend fun enable(pcId: String, sessionEpoch: Int, scope: CoroutineScope): Int? {
        val ready = owner.enable(HOLDER, pcId, sessionEpoch, onWifi = true, scope, wifiFlagOnly = true) as? WirelessResult.Ready ?: return null
        synchronized(this) {
            offLater?.cancel()
            offLater = scope.launch {
                delay(ON_MILLIS)
                disable()
            }
        }
        return ready.port
    }

    @Synchronized
    fun disable() {
        offLater?.cancel()
        offLater = null
        owner.release(HOLDER)
    }

    private companion object {
        const val HOLDER = "migration"
        const val ON_MILLIS = 60_000L
    }
}
