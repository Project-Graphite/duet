package com.projectgraphite.duet.core.link

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.ShortcutInfo
import android.graphics.drawable.Icon
import android.os.Build
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.PairedPc

object ShareTargets {
    const val CATEGORY = "com.projectgraphite.duet.category.SEND_TO_PC"
    private const val PREFIX = "share:"
    private const val RANK = 100

    fun shortcutId(pcId: String) = PREFIX + pcId

    fun pcId(shortcutId: String?) = shortcutId?.takeIf { it.startsWith(PREFIX) }?.removePrefix(PREFIX)

    fun shortcuts(context: Context, pcs: List<PairedPc>, launcher: ComponentName?) = pcs.map { pc ->
        ShortcutInfo.Builder(context, shortcutId(pc.id))
            .setShortLabel(context.getString(R.string.share_target_label, pc.name))
            .setIcon(Icon.createWithResource(context, R.drawable.ic_stat_duet))
            .setIntent(Intent(Intent.ACTION_MAIN).setComponent(launcher))
            .setCategories(setOf(CATEGORY))
            .setRank(RANK)
            .apply { if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) setLongLived(true) }
            .build()
    }
}
