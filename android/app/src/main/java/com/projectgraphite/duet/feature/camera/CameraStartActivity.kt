package com.projectgraphite.duet.feature.camera

import android.app.Activity
import com.projectgraphite.duet.feature

class CameraStartActivity : Activity() {
    override fun onResume() {
        super.onResume()
        feature<CameraFeature>().refresh()
        window.decorView.postDelayed(::finish, FINISH_DELAY_MILLIS)
    }

    private companion object {
        const val FINISH_DELAY_MILLIS = 500L
    }
}
