package com.projectgraphite.duet.core.capture

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import com.projectgraphite.duet.link

class CaptureActivity : ComponentActivity() {
    private val requestId get() = intent.getStringExtra(ScreenCapture.CONSENT_ID)
    private val consent = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
        link.capture.answer(requestId, result.resultCode, result.data)
        finish()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (savedInstanceState == null) {
            val prompt = link.capture.consentIntent(requestId)
            if (prompt == null) finish() else consent.launch(prompt)
        }
    }
}
