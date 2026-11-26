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
    val Line = Color(0xFF26262C)
    val LineSoft = Color(0xFF1C1C21)
    val Ink = Color(0xFFE8E8EA)
    val Muted = Color(0xFF8B8B95)
    val Faint = Color(0xFF7D7D87)
    val Live = Color(0xFF46B97A)
    val Wip = Color(0xFFD7A54A)
    val Danger = Color(0xFFF2A09A)

    val Space1 = 4.dp
    val Space2 = 8.dp
    val Space3 = 12.dp
    val Space4 = 16.dp
    val Space6 = 24.dp
    val Space8 = 32.dp

    val FieldShape = RoundedCornerShape(8.dp)
    val CardShape = RoundedCornerShape(16.dp)

    val Title = TextStyle(fontSize = 24.sp, lineHeight = 1.2.em, fontWeight = FontWeight.SemiBold, letterSpacing = (-0.02).em)
    val H2 = TextStyle(fontSize = 18.sp, lineHeight = 1.3.em, fontWeight = FontWeight.SemiBold)
    val H3 = TextStyle(fontSize = 15.sp, lineHeight = 1.4.em, fontWeight = FontWeight.SemiBold)
    val Body = TextStyle(fontSize = 15.sp, lineHeight = 1.55.em)
    val Small = TextStyle(fontSize = 13.sp, lineHeight = 1.5.em)
    val Micro = TextStyle(fontSize = 12.sp, lineHeight = 1.4.em)
    val Mono = TextStyle(fontFamily = FontFamily.Monospace, fontSize = 12.sp, lineHeight = 1.4.em)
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
