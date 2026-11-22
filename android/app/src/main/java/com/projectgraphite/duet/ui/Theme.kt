package com.projectgraphite.duet.ui

import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp

object Graphite {
    val Paper = Color(0xFF0C0C0E)
    val Surface = Color(0xFF131316)
    val Raised = Color(0xFF18181C)
    val Line = Color(0xFF26262C)
    val LineSoft = Color(0xFF1C1C21)
    val Ink = Color(0xFFE8E8EA)
    val Muted = Color(0xFF8B8B95)
    val Faint = Color(0xFF7D7D87)
    val Live = Color(0xFF46B97A)
    val Wip = Color(0xFFD7A54A)
    val Danger = Color(0xFFF2A09A)

    val FieldShape = RoundedCornerShape(8.dp)
    val PanelShape = RoundedCornerShape(12.dp)
    val CardShape = RoundedCornerShape(16.dp)

    val PageTitle = TextStyle(fontSize = 32.sp, lineHeight = 35.sp, fontWeight = FontWeight(640), letterSpacing = (-0.036).em)
    val Title = TextStyle(fontSize = 24.sp, lineHeight = 29.sp, fontWeight = FontWeight.SemiBold, letterSpacing = (-0.02).em)
    val H3 = TextStyle(fontSize = 15.sp, lineHeight = 21.sp, fontWeight = FontWeight.SemiBold)
    val Body = TextStyle(fontSize = 15.sp, lineHeight = 23.sp)
    val Small = TextStyle(fontSize = 13.sp, lineHeight = 19.5.sp)
    val Micro = TextStyle(fontSize = 12.sp, lineHeight = 17.sp)
    val Mono = TextStyle(fontFamily = FontFamily.Monospace, fontSize = 12.sp, lineHeight = 17.sp)
}

@Composable
fun DuetTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = darkColorScheme(
            primary = Graphite.Ink,
            onPrimary = Graphite.Paper,
            background = Graphite.Paper,
            onBackground = Graphite.Ink,
            surface = Graphite.Surface,
            onSurface = Graphite.Ink,
            onSurfaceVariant = Graphite.Muted,
            outline = Graphite.Line,
            error = Graphite.Danger,
        ),
        typography = Typography(bodyLarge = Graphite.Body, bodyMedium = Graphite.Small, bodySmall = Graphite.Micro),
    ) {
        CompositionLocalProvider(LocalContentColor provides Graphite.Ink, content = content)
    }
}
