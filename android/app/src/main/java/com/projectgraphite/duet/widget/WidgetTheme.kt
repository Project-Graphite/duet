package com.projectgraphite.duet.widget

import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle as ComposeTextStyle
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.glance.GlanceModifier
import androidx.glance.Image
import androidx.glance.ImageProvider
import androidx.glance.action.Action
import androidx.glance.action.clickable
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.background
import androidx.glance.color.ColorProvider
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.padding
import androidx.glance.layout.size
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextAlign
import androidx.glance.text.TextStyle
import androidx.glance.unit.ColorProvider
import androidx.glance.ColorFilter
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.ui.design.DarkPalette
import com.projectgraphite.duet.ui.design.LightPalette
import com.projectgraphite.duet.ui.design.Palette
import com.projectgraphite.duet.ui.design.Radius
import com.projectgraphite.duet.ui.design.Space
import com.projectgraphite.duet.ui.design.TypeScale

internal object WidgetColors {
    val surface = pair(Palette::surface)
    val raised = pair(Palette::surfaceRaised)
    val text = pair(Palette::text)
    val muted = pair(Palette::textMuted)
    val faint = pair(Palette::textFaint)
    val accent = pair(Palette::accent)
    val onAccent = pair(Palette::onAccent)
    val positive = pair(Palette::positive)
    val warning = pair(Palette::warning)
    val danger = pair(Palette::danger)

    private fun pair(of: (Palette) -> Color): ColorProvider = ColorProvider(day = of(LightPalette), night = of(DarkPalette))
}

internal fun LinkState.dot() = when (this) {
    LinkState.Connected -> WidgetColors.positive
    LinkState.Waiting, LinkState.Connecting, LinkState.Pairing, LinkState.Reconnecting -> WidgetColors.warning
    LinkState.CouldNotConnect -> WidgetColors.danger
    LinkState.NotPaired, LinkState.Disconnected, LinkState.Stopped -> WidgetColors.muted
}

internal fun widgetText(style: ComposeTextStyle, color: ColorProvider = WidgetColors.text, align: TextAlign? = null) = TextStyle(
    color = color,
    textAlign = align,
    fontSize = style.fontSize,
    fontWeight = if ((style.fontWeight?.weight ?: 400) >= 600) FontWeight.Bold else if ((style.fontWeight?.weight ?: 400) >= 500) FontWeight.Medium else FontWeight.Normal,
)

internal val TITLE = TypeScale.headline
internal val BODY = TypeScale.small
internal val CAPTION = TypeScale.caption

@Composable
internal fun WidgetRoot(open: Action, content: @Composable () -> Unit) {
    Box(
        GlanceModifier.fillMaxSize().appWidgetBackground().background(WidgetColors.surface).cornerRadius(Radius.xl).clickable(open).padding(Space.m),
        contentAlignment = Alignment.Center,
    ) { content() }
}

@Composable
internal fun WidgetIcon(icon: Int, description: String?, tint: ColorProvider, size: Dp, modifier: GlanceModifier = GlanceModifier) =
    Image(ImageProvider(icon), description, modifier.size(size), colorFilter = ColorFilter.tint(tint))

@Composable
internal fun RoundButton(icon: Int, description: String, action: Action, enabled: Boolean, size: Dp, modifier: GlanceModifier = GlanceModifier) {
    Box(modifier.size(size).background(WidgetColors.raised).cornerRadius(size / 2).clickable(action), contentAlignment = Alignment.Center) {
        WidgetIcon(icon, description, if (enabled) WidgetColors.text else WidgetColors.faint, size / 2)
    }
}

@Composable
internal fun Dot(color: ColorProvider) = Box(GlanceModifier.size(8.dp).background(color).cornerRadius(4.dp)) { }

@Composable
internal fun Caption(text: String, color: ColorProvider = WidgetColors.muted, modifier: GlanceModifier = GlanceModifier) =
    Text(text, modifier, style = widgetText(CAPTION, color), maxLines = 2)
