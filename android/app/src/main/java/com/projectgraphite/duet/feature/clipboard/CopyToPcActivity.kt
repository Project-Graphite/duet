package com.projectgraphite.duet.feature.clipboard

import android.app.Activity
import android.content.Intent
import android.os.Bundle
import com.projectgraphite.duet.feature

class CopyToPcActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        intent.getCharSequenceExtra(Intent.EXTRA_PROCESS_TEXT)?.toString()?.let { feature<ClipboardFeature>().copyToPc(it, intent.hasPrivateClip()) }
        finish()
    }
}
