package com.projectgraphite.duet.ui.design

import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.staticCompositionLocalOf

val LocalPalette = staticCompositionLocalOf { DarkPalette }
val LocalReducedMotion = staticCompositionLocalOf { false }

object Duet {
    val colors: Palette
        @Composable @ReadOnlyComposable get() = LocalPalette.current

    val reducedMotion: Boolean
        @Composable @ReadOnlyComposable get() = LocalReducedMotion.current
}

object Shapes {
    val small = RoundedCornerShape(Radius.s)
    val medium = RoundedCornerShape(Radius.m)
    val large = RoundedCornerShape(Radius.l)
    val sheet = RoundedCornerShape(topStart = Radius.xl, topEnd = Radius.xl)
    val pill = CircleShape
}

@Composable
fun DuetTheme(dark: Boolean, reducedMotion: Boolean, content: @Composable () -> Unit) {
    val palette = if (dark) DarkPalette else LightPalette
    val scheme = if (dark) {
        darkColorScheme(
            primary = palette.accent, onPrimary = palette.onAccent, secondary = palette.accent2, onSecondary = palette.onAccent2,
            background = palette.background, onBackground = palette.text, surface = palette.surface, onSurface = palette.text,
            surfaceVariant = palette.surfaceRaised, onSurfaceVariant = palette.textMuted, outline = palette.outline, error = palette.danger,
        )
    } else {
        lightColorScheme(
            primary = palette.accent, onPrimary = palette.onAccent, secondary = palette.accent2, onSecondary = palette.onAccent2,
            background = palette.background, onBackground = palette.text, surface = palette.surface, onSurface = palette.text,
            surfaceVariant = palette.surfaceRaised, onSurfaceVariant = palette.textMuted, outline = palette.outline, error = palette.danger,
        )
    }
    MaterialTheme(
        colorScheme = scheme,
        typography = Typography(bodyLarge = TypeScale.body, bodyMedium = TypeScale.small, bodySmall = TypeScale.caption, labelLarge = TypeScale.label),
    ) {
        CompositionLocalProvider(LocalPalette provides palette, LocalReducedMotion provides reducedMotion, LocalContentColor provides palette.text, content = content)
    }
}
