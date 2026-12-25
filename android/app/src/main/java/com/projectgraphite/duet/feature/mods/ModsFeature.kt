package com.projectgraphite.duet.feature.mods

import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.DuetJson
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

class ModsFeature(private val host: FeatureHost, private val tileService: Class<*>) : Feature {
    private val context = host.context
    private val requests = AtomicInteger()
    private val _state = MutableStateFlow(ModsState())
    val state: StateFlow<ModsState> = _state.asStateFlow()
    private val _tile = MutableStateFlow(host.preferences.text(TILE)?.let { DuetJson.decodeFromString<ModKey>(it) })
    val tile: StateFlow<ModKey?> = _tile.asStateFlow()

    override val messageTypes = setOf("mods", "modPressed")
    override val actions = setOf(PRESS_TILE)
    override val quickActions get() = listOfNotNull(tile.value?.let { key -> QuickAction("mod", key.title) { ActionReceiver.intent(it, PRESS_TILE) } })

    init {
        offerTile()
    }

    private fun offerTile() = context.packageManager.setComponentEnabledSetting(
        ComponentName(context, tileService),
        if (tile.value != null) PackageManager.COMPONENT_ENABLED_STATE_DEFAULT else PackageManager.COMPONENT_ENABLED_STATE_DISABLED,
        PackageManager.DONT_KILL_APP,
    )

    override fun connected(route: RouteKind) = look()

    override fun disconnected() {
        _state.value = ModsState()
    }

    override fun receive(type: String, body: JsonObject) {
        if (type == "mods") {
            val mods = body.decode<ModsState>()
            _state.value = mods
            val offered = mods.tile?.copy(running = false, on = false)
            if (offered != tile.value) {
                host.preferences.text(TILE, offered?.let(DuetJson::encodeToString))
                _tile.value = offered
                offerTile()
            }
            return
        }
        val pressed = body.decode<ModPressed>()
        host.feedback(pressed.text ?: context.getString(if (pressed.ok) R.string.mod_done else R.string.mod_no_answer))
    }

    override val home: Flow<FeatureHome> = combine(host.status, state) { link, mods ->
        val unavailable = link.unavailable?.resolve(context)
        FeatureHome(switches = mods.keys.filter { it.running }.map { key -> Quick(key.title, key.title, DuetIcons.named(key.icon) ?: DuetIcons.power, key.on, unavailable) { press(key.id) } })
    }

    suspend fun keepCurrent() {
        while (true) {
            look()
            delay(if (host.savingData) SAVING_MILLIS else LOOK_MILLIS)
        }
    }

    override fun perform(intent: Intent) {
        tile.value?.let { press(it.id) }
    }

    private fun press(key: String) {
        if (!host.post(ModPress(requests.incrementAndGet(), key))) host.feedback(host.status.value.unavailable?.resolve(context) ?: context.getString(R.string.not_connected_to_pc))
    }

    private fun look() {
        host.post(ModsLook())
    }

    private companion object {
        const val TILE = "mods.tile"
        const val PRESS_TILE = "com.projectgraphite.duet.PRESS_MOD_TILE"
        const val LOOK_MILLIS = 5_000L
        const val SAVING_MILLIS = 60_000L
    }
}