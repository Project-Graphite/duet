package com.projectgraphite.duet.feature.pcremote

import android.net.Uri
import com.projectgraphite.duet.R
import androidx.compose.ui.res.stringResource
import android.os.Bundle
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.window.Dialog
import com.projectgraphite.duet.core.Appearance
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.link
import com.projectgraphite.duet.ui.design.ButtonStyle
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.DuetButton
import com.projectgraphite.duet.ui.design.DuetTheme
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale

class OpenOnPcActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val remote = feature<PcRemoteFeature>()
        val request = remote.linkToOpen(intent)
        if (request == null) {
            finish()
            return
        }
        setContent {
            val appearance by link.preferences.appearance.state.collectAsState()
            val dark = when (appearance) {
                Appearance.Dark -> true
                Appearance.Light -> false
                Appearance.System -> isSystemInDarkTheme()
            }
            DuetTheme(dark, Settings.Global.getFloat(contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) == 0f) {
                Dialog(onDismissRequest = ::finish) {
                    Surface(color = Duet.colors.surface, shape = Shapes.large) {
                        Column(Modifier.verticalScroll(rememberScrollState()).padding(Space.xl), verticalArrangement = Arrangement.spacedBy(Space.s)) {
                            Text(stringResource(R.string.pcremote_open_on_pc, request.pcName), style = TypeScale.headline, modifier = Modifier.semantics { heading() })
                            Text(Uri.parse(request.url).host ?: request.url, style = TypeScale.bodyStrong)
                            Text(request.url, style = TypeScale.caption, color = Duet.colors.textMuted, maxLines = 2, overflow = TextOverflow.Ellipsis)
                            Row(Modifier.padding(top = Space.s), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
                                DuetButton(stringResource(R.string.pcremote_cancel), ButtonStyle.Secondary, true, Modifier.weight(1f), onClick = ::finish)
                                DuetButton(stringResource(R.string.pcremote_open), ButtonStyle.Primary, true, Modifier.weight(1f)) {
                                    remote.openOnPc(request.url)
                                    finish()
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
