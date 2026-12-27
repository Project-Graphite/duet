package com.projectgraphite.duet.feature.mods

import android.app.NotificationManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.util.AtomicFile
import androidx.core.app.RemoteInput
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.BooleanPreference
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LocalToggle
import com.projectgraphite.duet.core.Page
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.Quick
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.conflate
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.flow.flatMapLatest
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.io.File
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger

@Serializable
data class KnownMods(val pc: String = "", val state: ModsState = ModsState())

private class Noticed(val pc: String, val notices: List<ModNotice>)

@OptIn(ExperimentalCoroutinesApi::class)
class ModsFeature(private val host: FeatureHost, private val tileService: Class<*>) : Feature {
    private val context = host.context
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)
    private val requests = AtomicInteger()
    private val waiting = ConcurrentHashMap<Int, CompletableDeferred<ModAnswer>>()
    private val places = ModPlaces()
    private val outbox = ModOutbox(context)
    private val notices = ModNotices(context, host.preferences, this)
    private val views = AtomicFile(File(context.filesDir, "mods.json"))
    private val drafts = ConcurrentHashMap<String, String>()
    private val tells = ConcurrentHashMap<String, BooleanPreference>()
    private val parts = mutableListOf<ModNotice>()

    private val known = host.preferences.text(KNOWN)?.let { DuetJson.decodeFromString<KnownMods>(it) } ?: KnownMods()
    @Volatile private var pc = known.pc
    private val _state = MutableStateFlow(known.state)
    val state: StateFlow<ModsState> = _state.asStateFlow()
    private val _tile = MutableStateFlow(host.preferences.text(TILE)?.let { DuetJson.decodeFromString<ModKey>(it) })
    val tile: StateFlow<ModKey?> = _tile.asStateFlow()
    val contents = places.contents
    val texts = outbox.texts
    val status = host.status
    private val _asking = MutableStateFlow(emptySet<Pair<ModPlace, JsonElement>>())
    val asking: StateFlow<Set<Pair<ModPlace, JsonElement>>> = _asking.asStateFlow()
    private val _closed = MutableSharedFlow<ModPlace>(extraBufferCapacity = 4)
    val closed: SharedFlow<ModPlace> = _closed.asSharedFlow()

    private var session = 0
    private val linked = MutableStateFlow(0)
    private val keysShown = MutableStateFlow(0)
    private val mayNotify = MutableStateFlow(notifies())
    private val noticed = MutableStateFlow<Noticed?>(null)
    private val telling = MutableStateFlow(host.preferences.text(TELLING)?.let { DuetJson.decodeFromString<Set<String>>(it) }.orEmpty())
    private val muted: Flow<Set<String>> = state.map { it.mods.map(LiveMod::id) }.distinctUntilChanged().flatMapLatest { mods ->
        if (mods.isEmpty()) MutableStateFlow(emptySet()) else combine(mods.map { mod -> tell(mod).state.map { mod to it } }) { all -> all.filterNot { it.second }.map { it.first }.toSet() }
    }

    override val messageTypes = setOf("mods", "modView", "modAnswer", "modPressed", "modNotices", "modNotify")
    override val actions = setOf(PRESS_TILE, ModNotices.ANSWER)
    override val quickActions get() = listOfNotNull(tile.value?.let { key -> QuickAction("mod", key.title) { ActionReceiver.intent(it, PRESS_TILE) } })

    init {
        offerTile()
        carryAgents(context, host.preferences, host.pairedPcs.value.map { it.id }, outbox)?.let { note(listOf(it)) }
        scope.launch(Dispatchers.IO) {
            if (views.baseFile.exists()) {
                places.load(DuetJson.decodeFromString<List<SavedView>>(views.readFully().decodeToString()))
                places.keepOnly(state.value.mods.map { it.id }.toSet())
            }
            places.contents.drop(1).conflate().collect { save() }
        }
        scope.launch { host.pairedPcs.collect(::forgetOthers) }
        scope.launch {
            val telling = combine(mayNotify, muted, state) { may, muted, mods -> may && mods.mods.any { it.id !in muted } }
            var told: Pair<Int, ModsShown>? = null
            combine(linked, places.shown, keysShown, telling) { session, views, keys, notices -> session to ModsShown(keys > 0, notices, views) }.collectLatest { now ->
                if (now.first == 0 || now == told) return@collectLatest
                delay(GATHERING_MILLIS)
                if (host.post(now.second)) told = now
            }
        }
        scope.launch {
            combine(noticed, places.shown, places.contents, muted) { notices, shown, contents, muted -> Triple(notices, muted, shown.mapNotNull { view -> contents[ModPlace(view.mod, view.widget, view.with)]?.view?.about?.let { view.mod to it } }.toSet()) }
                .distinctUntilChanged().conflate().collect { (list, muted, open) -> list?.let { notices.show(it.pc, it.notices, state.value) { notice -> notice.mod !in muted && (notice.mod to notice.about) !in open } } }
        }
    }

    private suspend fun save() {
        DuetJson.encodeToString(places.saved()).encodeToByteArray().let { bytes ->
            val out = views.startWrite()
            out.write(bytes)
            views.finishWrite(out)
        }
        delay(SAVING_VIEWS_MILLIS)
    }

    private fun forgetOthers(pcs: List<PairedPc>) {
        val ids = pcs.map { it.id }.toSet()
        outbox.drop { it.pc !in ids && (it.pc.isNotEmpty() || ids.isEmpty()) }
        notices.forget(ids, state.value)
        if (pc.isNotEmpty() && pc !in ids) know("", ModsState())
    }

    private fun know(from: String, said: ModsState) {
        val before = state.value
        val moved = from != pc
        pc = from
        _state.value = said
        if (moved) places.keepOnly(emptySet())
        if (!moved && said.mods == before.mods && said.v == before.v) return
        host.preferences.text(KNOWN, DuetJson.encodeToString(KnownMods(from, said.copy(keys = emptyList()))))
        val mods = said.mods.map { it.id }.toSet()
        places.keepOnly(mods)
        notices.keepChannels(mods)
    }

    private fun offerTile() = context.packageManager.setComponentEnabledSetting(
        ComponentName(context, tileService),
        if (tile.value != null) PackageManager.COMPONENT_ENABLED_STATE_DEFAULT else PackageManager.COMPONENT_ENABLED_STATE_DISABLED,
        PackageManager.DONT_KILL_APP,
    )

    private fun notifies() = context.getSystemService(NotificationManager::class.java).areNotificationsEnabled()

    private fun tell(mod: String) = tells.getOrPut(mod) { host.preferences.flag(TELL + mod, true) }

    override fun refresh() {
        mayNotify.value = notifies()
    }

    override fun focused(context: Context) = notices.gather(state.value)

    override fun connected(route: RouteKind) {
        disconnected()
        mayNotify.value = notifies()
        places.again()
        parts.clear()
        session++
        look()
        if (pc == host.connectedPc.value?.id && state.value.speaks) talk()
    }

    private fun talk() {
        linked.value = session
        resend { true }
    }

    override fun disconnected() {
        linked.value = 0
        _state.update { it.copy(keys = emptyList()) }
        noticed.value = null
        notices.leave(state.value)
        lose()
    }

    private fun lose() = waiting.keys.toList().forEach { waiting.remove(it)?.complete(ModAnswer.Lost) }

    override fun receive(type: String, body: JsonObject) {
        when (type) {
            "mods" -> {
                val said = body.decode<ModsState>()
                know(host.connectedPc.value?.id ?: return, said)
                offer(said.tile?.copy(running = false, on = false))
                if (!said.speaks) linked.value = 0 else if (linked.value != session) talk()
            }
            "modView" -> {
                val place = places.receive(body.time("id") ?: return, body["view"] as? JsonObject ?: return) ?: return
                val view = contents.value[place]?.view
                scope.launch { view?.prepare() }
                outbox.drop { it.standing == Standing.Sent && it.pc == pc && it.standsIn(place, view) }
                resend { it.mod == place.mod }
            }
            "modAnswer" -> waiting.remove(body.time("request")?.toInt())?.complete(modAnswer(body))
            "modPressed" -> body.decode<ModPressed>().let { pressed ->
                waiting.remove(pressed.request)?.complete(
                    if (pressed.ok) ModAnswer.Value(JsonPrimitive(pressed.text ?: context.getString(R.string.mod_done))) else ModAnswer.Refused(pressed.text ?: context.getString(R.string.mod_no_answer)),
                )
            }
            "modNotices" -> {
                parts += body.objects("notices").map(::ModNotice)
                if (body.flag("more")) return
                val whole = parts.toList()
                parts.clear()
                note(whole.map { it.mod })
                noticed.value = Noticed(pc, whole)
            }
            "modNotify" -> state.value.of(body.text("mod"))?.let { mod ->
                note(listOf(mod.id))
                if (tell(mod.id).state.value) notices.once(mod, body.text("title"), body.text("text"))
            }
        }
    }

    private fun offer(offered: ModKey?) {
        if (offered == tile.value) return
        host.preferences.text(TILE, offered?.let(DuetJson::encodeToString))
        _tile.value = offered
        offerTile()
    }

    private fun note(mods: List<String>) {
        if (telling.value.containsAll(mods)) return
        telling.update { it + mods }
        host.preferences.text(TELLING, DuetJson.encodeToString(telling.value))
    }

    override val home: Flow<FeatureHome> = combine(host.status, state, noticed, telling) { link, mods, noticed, telling ->
        val unavailable = link.unavailable?.resolve(context)
        val asks = noticed?.notices.orEmpty().filter { it.asks }.groupingBy { it.mod }.eachCount()
        val tabs = mods.mods.flatMap { mod -> mod.widgets.orEmpty().filter { it.page }.map { modPage(mod, it) } }.take(TABS).toSet()
        FeatureHome(
            switches = mods.keys.filter { it.running }.map { key -> Quick(key.title, key.title, DuetIcons.named(key.icon.orEmpty()) ?: DuetIcons.power, key.on, unavailable) { press(key.id) } },
            pages = mods.mods.flatMap { mod ->
                mod.widgets.orEmpty().ifEmpty { listOf(null) }.map { widget ->
                    val id = modPage(mod, widget)
                    Page(id, widget?.name ?: mod.name, modIcon(widget?.icon ?: mod.icon), if (widget == mod.front) asks[mod.id] ?: 0 else 0, listed = id in tabs, further = widget?.page == true && id !in tabs) { ModPage(this, mod, widget, it) }
                }
            },
            toggles = mods.mods.filter { it.id in telling }.map { LocalToggle(context.getString(R.string.mod_toggle_notify, it.name), context.getString(R.string.mod_toggle_notify_detail), tell(it.id)) },
        )
    }

    suspend fun keepCurrent() {
        keysShown.update { it + 1 }
        try {
            state.map { it.speaks }.distinctUntilChanged().collectLatest { speaks ->
                while (!speaks) {
                    look()
                    delay(if (host.savingData) SAVING_MILLIS else LOOK_MILLIS)
                }
            }
        } finally {
            keysShown.update { it - 1 }
        }
    }

    fun show(place: ModPlace) = places.show(place)

    fun hide(place: ModPlace) = places.hide(place)

    fun afresh(place: ModPlace) = places.afresh(place)

    fun draft(key: String) = drafts["$pc/$key"].orEmpty()

    fun draft(key: String, text: String) {
        if (text.isEmpty()) drafts.remove("$pc/$key") else drafts["$pc/$key"] = text
    }

    fun press(place: ModPlace, with: JsonElement, text: String? = null, chosen: Map<String, List<String>>? = null, done: () -> Unit = {}) = ask(place, with, { ModAsk(it, place.mod, "press", with, text, chosen) }) { answer ->
        when (answer) {
            is ModAnswer.Value -> {
                withContext(Dispatchers.Main) { done() }
                when (val value = answer.value) {
                    is JsonPrimitive -> if (value.isString) host.feedback(value.content)
                    is JsonObject -> {
                        value.text("say").ifEmpty { null }?.let(host::feedback)
                        (value["view"] as? JsonObject)?.let { places.replace(place, modView(it)) }
                        if (value.flag("close")) _closed.tryEmit(place)
                    }
                    else -> Unit
                }
            }
            else -> host.feedback(problem(answer))
        }
    }

    fun earlier(place: ModPlace, with: JsonElement) = ask(place, with, { ModAsk(it, place.mod, "open", with) }) { answer ->
        val view = ((answer as? ModAnswer.Value)?.value as? JsonObject)?.let { modView(it) }
        view?.prepare()
        if (view != null && view.problem == null) places.precede(place, with, view) else host.feedback(view?.problem ?: problem(answer))
    }

    private fun ask(place: ModPlace, with: JsonElement, message: (Int) -> ModAsk, answered: suspend (ModAnswer) -> Unit) {
        val mark = place to with
        if (mark in asking.value) return
        _asking.update { it + mark }
        val answer = put(message)
        scope.launch {
            val said = answer.await()
            answered(said)
            _asking.update { it - mark }
        }
    }

    private inline fun <reified T> put(message: (Int) -> T): CompletableDeferred<ModAnswer> {
        val request = requests.incrementAndGet()
        val answer = CompletableDeferred<ModAnswer>()
        waiting[request] = answer
        if (!host.post(message(request))) waiting.remove(request)?.complete(ModAnswer.Offline)
        val silence = scope.launch {
            do delay(ANSWER_MILLIS) while (host.status.value.switching)
            waiting.remove(request)?.complete(ModAnswer.Silent)
        }
        answer.invokeOnCompletion { silence.cancel() }
        return answer
    }

    private fun problem(answer: ModAnswer) = when (answer) {
        is ModAnswer.Refused -> answer.why
        ModAnswer.Lost -> context.getString(R.string.mod_lost)
        ModAnswer.Offline -> host.status.value.unavailable?.resolve(context) ?: context.getString(R.string.not_connected_to_pc)
        else -> context.getString(R.string.mod_silent)
    }

    fun write(place: ModPlace, row: WriteRow, text: String, chosen: Map<String, List<String>>?) = keep(KeptText(pc, place.mod, row.press, text, chosen, row.about, place))

    private fun keep(text: KeptText) {
        outbox.add(text)
        deliver(text.once)
    }

    fun sendAgain(text: KeptText) {
        outbox.drop { it.once == text.once }
        keep(KeptText(text.pc.ifEmpty { pc }, text.mod, text.press, text.text, text.chosen, text.about, text.place, text.notice))
    }

    fun kept(place: ModPlace, view: ModView?, texts: List<KeptText>) = texts.filter { it.isOf(pc) && it.standsIn(place, view) }

    fun takeBack(text: KeptText) = outbox.drop { it.once == text.once && it.returns }

    private fun resend(which: (KeptText) -> Boolean) = outbox.waiting(pc).filter(which).forEach { text ->
        val wait = text.notBefore - System.currentTimeMillis()
        if (wait <= 0) deliver(text.once)
        else scope.launch {
            delay(wait)
            deliver(text.once)
        }
    }

    private fun deliver(once: String) {
        val text = (if (linked.value == 0) null else outbox.takeOut(once, pc, System.currentTimeMillis()))
            ?: return outbox.texts.value.firstOrNull { it.once == once }?.let(::tellNotice) ?: Unit
        val answer = put { ModAsk(it, text.mod, "press", text.press, text.text, text.chosen, once) }
        scope.launch {
            val said = answer.await()
            outbox.change(once) { it.answered(said, System.currentTimeMillis()) }
            outbox.texts.value.firstOrNull { it.once == once }?.let(::tellNotice)
            delay(if (host.savingData) SAVING_SETTLING_MILLIS else SETTLING_MILLIS)
            outbox.texts.value.firstOrNull { it.once == once && it.standing == Standing.Sent }?.let { sent -> places.again { sent.standsIn(it, contents.value[it]?.view) } }
        }
    }

    private fun tellNotice(text: KeptText) {
        val notice = text.notice ?: return
        when (text.standing) {
            Standing.Sending -> Unit
            Standing.Sent -> notices.answered(notice)
            Standing.Waiting -> notices.says(notice, text.words ?: context.getString(R.string.mod_waits_for_pc))
            Standing.Failed -> notices.says(notice, text.words.orEmpty())
            Standing.Unsure -> notices.says(notice, context.getString(R.string.mod_unsure))
        }
    }

    override fun perform(intent: Intent) {
        if (intent.action == PRESS_TILE) return tile.value?.let { press(it.id) } ?: Unit
        val item = intent.getStringExtra(ModNotices.EXTRA_ITEM)!!
        val mod = intent.getStringExtra(ModNotices.EXTRA_MOD)!!
        val press = DuetJson.parseToJsonElement(intent.getStringExtra(ModNotices.EXTRA_PRESS)!!)
        val about = intent.getStringExtra(ModNotices.EXTRA_ABOUT)
        val written = RemoteInput.getResultsFromIntent(intent)?.getCharSequence(ModNotices.EXTRA_TEXT)?.toString()
        val pc = item.substringBefore('/')
        if (written != null) notices.replied(item)
        if (written?.isBlank() == true) return notices.restore(item)
        if (written != null && about != null) return keep(KeptText(pc, mod, press, written, about = about, notice = item))
        if (host.connectedPc.value?.id != pc) return host.feedback(problem(ModAnswer.Offline))
        val answer = put { ModAsk(it, mod, "press", press, written) }
        scope.launch {
            when (val said = answer.await()) {
                is ModAnswer.Value -> notices.answered(item)
                else -> notices.says(item, problem(said))
            }
        }
    }

    private fun press(key: String) {
        val answer = put { ModPress(it, key) }
        scope.launch {
            when (val said = answer.await()) {
                is ModAnswer.Value -> host.feedback((said.value as JsonPrimitive).content)
                else -> host.feedback(problem(said))
            }
        }
    }

    private fun look() {
        host.post(ModsLook())
    }

    private companion object {
        const val TILE = "mods.tile"
        const val KNOWN = "mods.known"
        const val TELLING = "mods.telling"
        const val PRESS_TILE = "com.projectgraphite.duet.PRESS_MOD_TILE"
        const val TABS = 2
        const val LOOK_MILLIS = 5_000L
        const val SAVING_MILLIS = 60_000L
        const val ANSWER_MILLIS = 30_000L
        const val GATHERING_MILLIS = 30L
        const val SETTLING_MILLIS = 800L
        const val SAVING_SETTLING_MILLIS = 4_000L
        const val SAVING_VIEWS_MILLIS = 30_000L
    }
}

internal const val TELL = "mods.tell."
internal const val MOD_PAGE = "mod:"

internal fun modPage(mod: LiveMod, widget: ModWidget?) = MOD_PAGE + mod.id + widget?.let { ":${it.id}" }.orEmpty()

internal fun modRoute(mod: LiveMod, open: JsonElement?) = if (open == null && mod.front == null) null else modPage(mod, mod.front) + open?.let { "/$it" }.orEmpty()

internal fun modIcon(name: String?) = DuetIcons.named(name.orEmpty()) ?: DuetIcons.puzzle
