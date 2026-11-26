package com.projectgraphite.duet.ui

import android.app.Activity
import android.content.ContentResolver
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.widget.Toast
import androidx.core.content.IntentCompat
import com.projectgraphite.duet.link
import com.projectgraphite.duet.link.LinkService

class ShareActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val uris = when (intent.action) {
            Intent.ACTION_SEND -> listOfNotNull(IntentCompat.getParcelableExtra(intent, Intent.EXTRA_STREAM, Uri::class.java))
            Intent.ACTION_SEND_MULTIPLE -> IntentCompat.getParcelableArrayListExtra(intent, Intent.EXTRA_STREAM, Uri::class.java).orEmpty()
            else -> emptyList()
        }.filter { it.scheme == ContentResolver.SCHEME_CONTENT }
        val text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString()
        when {
            uris.isNotEmpty() && link.connectedPc.value == null -> Toast.makeText(this, LinkService.NOT_CONNECTED, Toast.LENGTH_SHORT).show()
            uris.isNotEmpty() -> try {
                LinkService.offerFiles(this, uris)
            } catch (denied: SecurityException) {
                Toast.makeText(this, "Duet can't read that file", Toast.LENGTH_SHORT).show()
            }
            text != null -> Toast.makeText(this, link.sendClipboard(text).message, Toast.LENGTH_SHORT).show()
        }
        finish()
    }
}
