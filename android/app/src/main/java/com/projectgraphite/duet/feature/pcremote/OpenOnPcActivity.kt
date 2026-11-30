package com.projectgraphite.duet.feature.pcremote

import android.app.Activity
import android.os.Bundle
import com.projectgraphite.duet.feature

class OpenOnPcActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        feature<PcRemoteFeature>().share(this, intent)
        finish()
    }
}
