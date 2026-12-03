package com.projectgraphite.duet.ui

import android.app.Activity
import android.os.Bundle
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.clipboard.ClipboardFeature
import com.projectgraphite.duet.feature.clipboard.hasPrivateClip
import com.projectgraphite.duet.link

class ShareActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (intent.hasPrivateClip() && link.included(feature<ClipboardFeature>()) && feature<ClipboardFeature>().share(this, intent)) {
            finish()
            return
        }
        link.features.filter(link::included).any { it.share(this, intent) }
        finish()
    }
}
