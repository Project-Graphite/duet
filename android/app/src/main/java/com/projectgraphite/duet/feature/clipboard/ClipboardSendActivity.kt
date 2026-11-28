package com.projectgraphite.duet.feature.clipboard

import android.app.Activity
import com.projectgraphite.duet.feature

class ClipboardSendActivity : Activity() {
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (!hasFocus || isFinishing) return
        feature<ClipboardFeature>().sendClipboard(this, onlyIfChanged = false, manual = true)
        finish()
    }
}
