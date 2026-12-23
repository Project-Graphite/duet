package com.projectgraphite.duet.ui

import android.app.Activity
import android.content.Intent
import android.os.Bundle
import android.widget.Toast
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.link.ShareTargets
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
import com.projectgraphite.duet.feature.clipboard.hasPrivateClip
import com.projectgraphite.duet.link

class ShareActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val target = ShareTargets.pcId(intent.getStringExtra(Intent.EXTRA_SHORTCUT_ID))
        if (target != null && link.connectedPc.value?.id != target) {
            Toast.makeText(this, getString(R.string.ui_pc_not_connected, link.trust.find(target)?.name ?: getString(R.string.ui_that_pc)), Toast.LENGTH_LONG).show()
            finish()
            return
        }
        if (intent.hasPrivateClip() && link.included(feature<ClipboardFeature>()) && feature<ClipboardFeature>().share(this, intent)) {
            finish()
            return
        }
        if (link.features.filter(link::included).none { it.share(this, intent) }) Toast.makeText(this, R.string.ui_cant_share, Toast.LENGTH_LONG).show()
        finish()
    }
}
