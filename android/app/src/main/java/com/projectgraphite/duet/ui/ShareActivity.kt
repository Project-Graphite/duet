package com.projectgraphite.duet.ui

import android.app.Activity
import android.os.Bundle
import android.widget.Toast
import com.projectgraphite.duet.core.NEEDS_LOCAL
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
import com.projectgraphite.duet.feature.clipboard.hasPrivateClip
import com.projectgraphite.duet.link

class ShareActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (intent.hasPrivateClip() && feature<ClipboardFeature>().share(this, intent)) {
            finish()
            return
        }
        if (link.features.any { it.share(this, intent) } && link.status.value.away) Toast.makeText(this, NEEDS_LOCAL, Toast.LENGTH_SHORT).show()
        finish()
    }
}
