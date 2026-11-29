package com.projectgraphite.duet.feature.clipboard

import android.app.Activity
import android.widget.Toast
import com.projectgraphite.duet.feature

class ClipboardSendActivity : Activity() {
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (!hasFocus || isFinishing) return
        val result = feature<ClipboardFeature>().sendClipboard(this, onlyIfChanged = false, manual = true)
        if (result == ClipboardSend.NeedsLocal) Toast.makeText(this, result.message, Toast.LENGTH_SHORT).show()
        finish()
    }
}
