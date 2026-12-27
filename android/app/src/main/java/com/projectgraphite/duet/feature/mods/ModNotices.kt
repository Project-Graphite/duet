package com.projectgraphite.duet.feature.mods

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.RemoteInput
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.ActionReceiver
import com.projectgraphite.duet.core.AppPreferences
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureNotifications
import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.serialization.Serializable

@Serializable
data class Raised(val look: Int, val up: Boolean, val asks: Boolean)

enum class NoticeStep { Raise, RaiseQuietly, Change, TakeBack, Leave }

internal fun noticeStep(before: Raised?, there: Boolean, look: Int, wanted: Boolean) = when {
    !wanted -> if (before?.up == true && there) NoticeStep.TakeBack else NoticeStep.Leave
    before == null -> NoticeStep.Raise
    !before.up -> NoticeStep.RaiseQuietly
    there && before.look != look -> NoticeStep.Change
    else -> NoticeStep.Leave
}

class ModNotices(private val context: Context, private val preferences: AppPreferences, owner: Feature) {
    private val manager = context.getSystemService(NotificationManager::class.java)
    private val notifications = FeatureNotifications(context, owner)
    private var raised = preferences.text(RAISED)?.let { DuetJson.decodeFromString<Map<String, Raised>>(it) }.orEmpty()
    private val posted = HashMap<String, Long>()
    private val replied = HashSet<String>()
    private var current = emptyMap<String, () -> NotificationCompat.Builder>()

    @Synchronized
    fun show(pc: String, notices: List<ModNotice>, mods: ModsState, wanted: (ModNotice) -> Boolean) {
        val there = notifications.items(NOTICE)
        val next = raised.filterKeys { !it.startsWith("$pc/") }.toMutableMap()
        val builders = HashMap<String, () -> NotificationCompat.Builder>()
        notices.forEach { notice ->
            val item = "$pc/${notice.name}"
            val before = raised[item]
            val look = notice.raw.hashCode()
            val mod = mods.of(notice.mod) ?: return@forEach
            builders[item] = { build(pc, mod, notice, true) }
            when (noticeStep(before, there(item, there), look, wanted(notice))) {
                NoticeStep.Raise -> post(item, build(pc, mod, notice, notice.quiet))
                NoticeStep.RaiseQuietly, NoticeStep.Change -> post(item, builders.getValue(item)())
                NoticeStep.TakeBack -> clear(item)
                NoticeStep.Leave -> {
                    next[item] = before ?: Raised(look, false, notice.asks)
                    return@forEach
                }
            }
            next[item] = Raised(look, wanted(notice), notice.asks)
        }
        (raised.keys - next.keys).forEach(::clear)
        current = builders
        remember(next, mods)
    }

    @Synchronized
    fun leave(mods: ModsState) {
        val there = notifications.items(NOTICE)
        remember(
            raised.mapValues { (item, known) ->
                if (!known.asks || !known.up || !there(item, there)) return@mapValues known
                clear(item)
                known.copy(up = false)
            },
            mods,
        )
    }

    @Synchronized
    fun forget(kept: Set<String>, mods: ModsState) {
        val gone = raised.keys.filter { it.substringBefore('/') !in kept }
        gone.forEach { notifications.cancel(NOTICE, it) }
        if (gone.isNotEmpty()) remember(raised - gone.toSet(), mods)
    }

    private fun there(item: String, there: Set<String>) = item in there || item in replied || System.currentTimeMillis() - (posted[item] ?: 0) < SETTLING_MILLIS

    private fun clear(item: String) {
        val again = current[item]?.takeIf { replied.remove(item) }
        if (again == null) notifications.cancel(NOTICE, item) else notifications.show(NOTICE, again().setTimeoutAfter(CLEARING_MILLIS).build(), item)
    }

    @Synchronized
    fun replied(item: String) {
        replied += item
    }

    private fun post(item: String, notification: NotificationCompat.Builder) {
        replied -= item
        posted[item] = System.currentTimeMillis()
        notifications.show(NOTICE, notification.build(), item)
    }

    private fun remember(next: Map<String, Raised>, mods: ModsState) {
        if (next != raised) preferences.text(RAISED, DuetJson.encodeToString(next))
        raised = next
        gather(mods)
    }

    @Synchronized
    fun gather(mods: ModsState) {
        val there = notifications.items(NOTICE)
        val groups = raised.filter { (item, known) -> known.up && there(item, there) }.keys.groupBy { it.split('/')[1] }
        (notifications.items(GROUP) - groups.keys).forEach { notifications.cancel(GROUP, it) }
        groups.filterValues { it.size > 1 }.forEach { (id, items) ->
            val mod = mods.of(id) ?: return@forEach
            notifications.show(GROUP, base(mod).setContentTitle(mod.name).setContentText(context.resources.getQuantityString(R.plurals.mod_notices, items.size, items.size)).setGroupSummary(true).setSilent(true).build(), id)
        }
    }

    fun once(mod: LiveMod, title: String, text: String) = notifications.show(ONCE, base(mod).setContentTitle(title.ifEmpty { mod.name }).says(text).build(), "${mod.id}/${System.nanoTime()}")

    @Synchronized
    fun answered(item: String) {
        posted.remove(item)
        clear(item)
    }

    @Synchronized
    fun restore(item: String) = current[item]?.let { post(item, it()) } ?: Unit

    @Synchronized
    fun says(item: String, words: String) {
        val shown = if (item in replied) current[item]?.invoke() else notifications.shown(NOTICE, item)?.let { NotificationCompat.Builder(context, it) }
        post(item, (shown ?: return).setContentText(words).setStyle(null).setSilent(true))
    }

    private fun NotificationCompat.Builder.says(text: String) = setContentText(text.lineSequence().firstOrNull().orEmpty()).setStyle(NotificationCompat.BigTextStyle().bigText(text))

    private fun build(pc: String, mod: LiveMod, notice: ModNotice, quietly: Boolean) = base(mod)
        .setContentTitle(notice.title.ifEmpty { mod.name })
        .says(notice.text)
        .setSilent(quietly)
        .apply {
            modRoute(mod, notice.open)?.let { setContentIntent(DuetNotifications.openPage(context, it)) }
            notice.until?.let { setTimeoutAfter((it - System.currentTimeMillis()).coerceAtLeast(1)) }
            notice.buttons.filter { it.press != null && it.confirm == null && !it.hold && (!it.guarded || Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) }.take(BUTTONS).forEachIndexed { index, button -> addAction(action(pc, notice, index, button)) }
        }

    private fun action(pc: String, notice: ModNotice, index: Int, button: ModButton): NotificationCompat.Action {
        val item = "$pc/${notice.name}"
        val press = Intent(context, ActionReceiver::class.java).setAction(ANSWER)
            .putExtra(EXTRA_ITEM, item).putExtra(EXTRA_MOD, notice.mod).putExtra(EXTRA_PRESS, button.press.toString()).putExtra(EXTRA_ABOUT, notice.about)
        val mutability = if (button.write != null && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) PendingIntent.FLAG_MUTABLE else if (button.write != null) 0 else PendingIntent.FLAG_IMMUTABLE
        return NotificationCompat.Action.Builder(0, button.title, PendingIntent.getBroadcast(context, "$item/$index/${button.press}".hashCode(), press, mutability or PendingIntent.FLAG_UPDATE_CURRENT))
            .setAuthenticationRequired(button.guarded)
            .apply { button.write?.let { addRemoteInput(RemoteInput.Builder(EXTRA_TEXT).setLabel(it.text("hint")).build()) } }
            .build()
    }

    private fun base(mod: LiveMod): NotificationCompat.Builder {
        val channel = "$CHANNEL${mod.id}"
        manager.createNotificationChannel(NotificationChannel(channel, mod.name, NotificationManager.IMPORTANCE_DEFAULT))
        return NotificationCompat.Builder(context, channel)
            .setSmallIcon(R.drawable.ic_stat_duet)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)
            .setGroup(channel)
            .setContentIntent(DuetNotifications.openApp(context))
            .setAutoCancel(true)
    }

    fun keepChannels(mods: Set<String>) = manager.notificationChannels.map { it.id }.filter { it.startsWith(CHANNEL) && it.removePrefix(CHANNEL) !in mods }.forEach(manager::deleteNotificationChannel)

    companion object {
        const val ANSWER = "com.projectgraphite.duet.ANSWER_MOD_NOTICE"
        const val EXTRA_ITEM = "item"
        const val EXTRA_MOD = "mod"
        const val EXTRA_PRESS = "press"
        const val EXTRA_ABOUT = "about"
        const val EXTRA_TEXT = "text"
        private const val RAISED = "mods.raised"
        private const val CHANNEL = "mod."
        private const val NOTICE = 1
        private const val GROUP = 2
        private const val ONCE = 3
        private const val BUTTONS = 3
        private const val SETTLING_MILLIS = 2_000L
        private const val CLEARING_MILLIS = 1_000L
    }
}
