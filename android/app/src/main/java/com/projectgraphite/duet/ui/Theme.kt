package com.projectgraphite.duet.ui

import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Shapes
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp

object Graphite {
    val Paper = Color(0xFF0C0C0E)
    val Surface = Color(0xFF131316)
    val Line = Color(0xFF26262C)
    val Ink = Color(0xFFE8E8EA)
    val Muted = Color(0xFF8B8B95)
    val Live = Color(0xFF46B97A)
    val Wip = Color(0xFFD7A54A)
    val Danger = Color(0xFFF2A09A)
}

@Composable
fun DuetTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = darkColorScheme(
            primary = Graphite.Ink,
            onPrimary = Graphite.Paper,
            secondary = Graphite.Muted,
            onSecondary = Graphite.Paper,
            background = Graphite.Paper,
            onBackground = Graphite.Ink,
            surface = Graphite.Surface,
            onSurface = Graphite.Ink,
            surfaceVariant = Graphite.Line,
            onSurfaceVariant = Graphite.Muted,
            surfaceContainerHigh = Graphite.Surface,
            outline = Graphite.Line,
            error = Graphite.Danger,
        ),
        shapes = Shapes(small = RoundedCornerShape(8.dp), medium = RoundedCornerShape(12.dp), large = RoundedCornerShape(12.dp)),
        content = content,
    )
}
