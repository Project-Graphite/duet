package com.projectgraphite.duet.feature.clipboard

import android.content.ClipboardManager
import android.widget.Toast
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.ui.ButtonStyle
import com.projectgraphite.duet.ui.GraphiteButton

@Composable
fun SendClipboardButton(clipboard: ClipboardFeature, connected: Boolean) {
    val context = LocalContext.current
    Spacer(Modifier.size(8.dp))
    GraphiteButton("Send clipboard to PC", ButtonStyle.Quiet, connected, Modifier.fillMaxWidth()) {
        val text = context.getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(context)?.toString()
        val message = if (text.isNullOrEmpty()) "Your clipboard is empty" else clipboard.send(text).message
        Toast.makeText(context, message, Toast.LENGTH_SHORT).show()
    }
}
