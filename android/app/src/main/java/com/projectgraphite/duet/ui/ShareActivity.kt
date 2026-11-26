package com.projectgraphite.duet.ui

import android.app.Activity
import android.os.Bundle
import com.projectgraphite.duet.link

class ShareActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        link.features.any { it.share(this, intent) }
        finish()
    }
}
