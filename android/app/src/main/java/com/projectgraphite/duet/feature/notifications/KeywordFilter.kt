package com.projectgraphite.duet.feature.notifications

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.input.InputTransformation
import androidx.compose.foundation.text.input.TextFieldLineLimits
import androidx.compose.foundation.text.input.maxLengthTrim
import androidx.compose.foundation.text.input.rememberTextFieldState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.R
import com.projectgraphite.duet.ui.design.Duet
import com.projectgraphite.duet.ui.design.Shapes
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale

@Composable
fun KeywordFilterRow(feature: NotificationsFeature) {
    val keywordsLabel = stringResource(R.string.notifications_keywords_label)
    val text = rememberTextFieldState(feature.keywords.value.joinToString(", "))
    LaunchedEffect(text) { snapshotFlow { text.text.toString() }.collect(feature::setKeywords) }
    Column(Modifier.padding(vertical = Space.xs), verticalArrangement = Arrangement.spacedBy(Space.xs)) {
        Text(stringResource(R.string.notifications_keywords_title), style = TypeScale.bodyStrong)
        Text(stringResource(R.string.notifications_keywords_hint), style = TypeScale.small, color = Duet.colors.textMuted)
        Surface(color = Duet.colors.surface, shape = Shapes.small, border = BorderStroke(1.dp, Duet.colors.outline)) {
            BasicTextField(
                state = text,
                inputTransformation = InputTransformation.maxLengthTrim(MAX_KEYWORDS * MAX_KEYWORD_LENGTH),
                lineLimits = TextFieldLineLimits.MultiLine(1, 4),
                textStyle = TypeScale.body.copy(color = Duet.colors.text),
                cursorBrush = SolidColor(Duet.colors.text),
                decorator = { field ->
                    Box {
                        if (text.text.isEmpty()) Text(stringResource(R.string.notifications_keywords_example), style = TypeScale.body, color = Duet.colors.textFaint, maxLines = 1)
                        field()
                    }
                },
                modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).padding(horizontal = Space.m, vertical = Space.m).semantics { contentDescription = keywordsLabel },
            )
        }
    }
}
