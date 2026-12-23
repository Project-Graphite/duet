package com.projectgraphite.duet.feature.files

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import com.projectgraphite.duet.core.LinkService
import com.projectgraphite.duet.feature

class FilePickActivity : ComponentActivity() {
    private val pick = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        if (uris.isNotEmpty()) feature<FilesFeature>().share(this, Intent(Intent.ACTION_SEND_MULTIPLE).putParcelableArrayListExtra(Intent.EXTRA_STREAM, ArrayList(uris)))
        finish()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        LinkService.showUi(this)
        if (savedInstanceState == null) pick.launch(arrayOf("*/*"))
    }

    override fun onDestroy() {
        LinkService.hideUi(this)
        super.onDestroy()
    }
}
