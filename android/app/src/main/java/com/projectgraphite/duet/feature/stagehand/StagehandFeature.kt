package com.projectgraphite.duet.feature.stagehand

import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import androidx.annotation.StringRes
import androidx.compose.ui.graphics.vector.ImageVector
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonObject
import java.util.concurrent.atomic.AtomicInteger

class StagehandFeature(private val host: FeatureHost, private val tile: Class<*>) : Feature {
    private val context = host.context
    private val everythingOff = QuickAction(EVERYTHING, context.getString(R.string.stagehand_everything_off)) { ActionReceiver.intent(it, EVERYTHING_OFF) }
    val offered = host.preferences.flag("stagehand.offered", false)
    private val requests = AtomicInteger()
    private val _state = MutableStateFlow(StagehandState())
    val state: StateFlow<StagehandState> = _state.asStateFlow()

    override val messageTypes = setOf("stagehand", "stagehandResult")
    override val actions = setOf(EVERYTHING_OFF)
    override val quickActions get() = if (offered.state.value) listOf(everythingOff) else emptyList()

    init {
        offerTile()
    }

    private fun offerTile() = context.packageManager.setComponentEnabledSetting(
        ComponentName(context, tile),
        if (offered.state.value) PackageManager.COMPONENT_ENABLED_STATE_DEFAULT else PackageManager.COMPONENT_ENABLED_STATE_DISABLED,
        PackageManager.DONT_KILL_APP,
    )

    override fun connected(route: RouteKind) = look()

    override fun disconnected() {
        _state.value = StagehandState()
    }

    override fun receive(type: String, body: JsonObject) {
        if (type == "stagehand") {
            val stagehand = body.decode<StagehandState>()
            _state.value = stagehand
            if (stagehand.on != offered.state.value) {
                offered.set(stagehand.on)
                offerTile()
            }
            return
        }
        val result = body.decode<StagehandResult>()
        host.feedback(result.text ?: context.getString(if (result.ok) R.string.stagehand_done else R.string.stagehand_no_answer))
    }

    override val home: Flow<FeatureHome> = combine(host.status, state) { link, stagehand ->
        val unavailable = link.unavailable?.resolve(context)
        FeatureHome(
            switches = if (!stagehand.running) emptyList() else listOf(
                quick(R.string.stagehand_lights, DuetIcons.bulb, stagehand.lights, unavailable, "lights"),
                quick(R.string.stagehand_screens, DuetIcons.monitor, stagehand.screens, unavailable, "screens"),
                quick(R.string.stagehand_everything_off, DuetIcons.power, stagehand.everythingOff, unavailable, EVERYTHING),
            ),
        )
    }

    private fun quick(@StringRes label: Int, icon: ImageVector, on: Boolean, unavailable: String?, name: String) = context.getString(label).let { Quick(it, it, icon, on, unavailable) { press(name) } }

    suspend fun keepCurrent() {
        while (true) {
            look()
            delay(if (host.savingData) SAVING_MILLIS else LOOK_MILLIS)
        }
    }

    override fun perform(intent: Intent) = press(EVERYTHING)

    private fun press(name: String) {
        if (!pcUnderstandsStagehand(host.connectedPcApp.value)) host.feedback(context.getString(R.string.stagehand_update_pc))
        else if (!host.post(StagehandPress(requests.incrementAndGet(), name))) host.feedback(host.status.value.unavailable?.resolve(context) ?: context.getString(R.string.not_connected_to_pc))
    }

    private fun look() {
        if (pcUnderstandsStagehand(host.connectedPcApp.value)) host.post(StagehandLook())
    }

    private companion object {
        const val EVERYTHING = "everything"
        const val EVERYTHING_OFF = "com.projectgraphite.duet.EVERYTHING_OFF"
        const val LOOK_MILLIS = 5_000L
        const val SAVING_MILLIS = 60_000L
    }
}
