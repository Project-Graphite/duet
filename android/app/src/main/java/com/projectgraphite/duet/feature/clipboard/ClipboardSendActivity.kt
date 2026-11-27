package com.projectgraphite.duet.feature.clipboard

import android.app.Activity
import android.widget.Toast
import com.projectgraphite.duet.feature

class ClipboardSendActivity : Activity() {
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (!hasFocus || isFinishing) return
        feature<ClipboardFeature>().sendClipboard(this, onlyIfChanged = false, manual = true).message?.let { Toast.makeText(this, it, Toast.LENGTH_SHORT).show() }
        finish()
    }
}
