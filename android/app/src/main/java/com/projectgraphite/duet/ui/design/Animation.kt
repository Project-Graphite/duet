package com.projectgraphite.duet.ui.design

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedContentTransitionScope
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.ContentTransform
import androidx.compose.animation.Crossfade
import androidx.compose.animation.EnterTransition
import androidx.compose.animation.ExitTransition
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.FiniteAnimationSpec
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.InteractionSource
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.drawOutline
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.LayoutDirection

@Composable
fun <T> motion(millis: Int = Motion.normal): FiniteAnimationSpec<T> = tween(if (Duet.reducedMotion) 0 else millis, easing = Motion.easing)

@Composable
fun Modifier.animatedSize(): Modifier = animateContentSize(motion())

@Composable
fun Modifier.pressFeedback(source: InteractionSource, shape: Shape?): Modifier {
    val down by source.collectIsPressedAsState()
    val progress by animateFloatAsState(if (down) 1f else 0f, motion(Motion.fast), label = "press")
    val tint = Duet.colors.accentSoft
    return graphicsLayer {
        val scale = 1f - (1f - PRESSED_SCALE) * progress
        scaleX = scale
        scaleY = scale
    }.drawWithContent {
        drawContent()
        if (shape != null && progress > 0f) drawOutline(shape.createOutline(size, layoutDirection, this), tint, alpha = progress)
    }
}

@Composable
fun Modifier.pressable(shape: Shape, enabled: Boolean = true, role: Role = Role.Button, onClickLabel: String? = null, onClick: () -> Unit): Modifier {
    val source = remember { MutableInteractionSource() }
    return pressFeedback(source, shape).clickable(source, null, enabled, onClickLabel, role, onClick)
}

@Composable
fun Reveal(visible: Boolean, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    AnimatedVisibility(
        visible,
        modifier,
        enter = expandVertically(motion(Motion.normal)) + fadeIn(motion(Motion.normal)),
        exit = shrinkVertically(motion(Motion.fast)) + fadeOut(motion(Motion.fast)),
    ) { content() }
}

@Composable
fun Appear(visible: Boolean, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    AnimatedVisibility(
        visible,
        modifier,
        enter = fadeIn(motion(Motion.normal)) + slideInVertically(motion(Motion.normal)) { it / SHIFT },
        exit = fadeOut(motion(Motion.fast)) + slideOutVertically(motion(Motion.fast)) { it / SHIFT },
    ) { content() }
}

@Composable
fun SlideFromStart(visible: Boolean, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    val flip = if (LocalLayoutDirection.current == LayoutDirection.Rtl) -1 else 1
    AnimatedVisibility(
        visible,
        modifier,
        enter = fadeIn(motion(Motion.normal)) + slideInHorizontally(motion(Motion.normal)) { -it * flip },
        exit = fadeOut(motion(Motion.fast)) + slideOutHorizontally(motion(Motion.fast)) { -it * flip },
    ) { content() }
}

@Composable
fun StatusText(text: String, style: TextStyle, color: Color, modifier: Modifier = Modifier, maxLines: Int = Int.MAX_VALUE) {
    Crossfade(text, modifier, motion(Motion.fast), label = "status") { Text(it, style = style, color = color, maxLines = maxLines, overflow = TextOverflow.Ellipsis) }
}

@Composable
fun <S> AxisTransition(target: S, modifier: Modifier = Modifier, forward: (initial: S, target: S) -> Boolean, content: @Composable (S) -> Unit) {
    val reduced = Duet.reducedMotion
    val flip = if (LocalLayoutDirection.current == LayoutDirection.Rtl) -1 else 1
    val fadeInSpec = motion<Float>(Motion.normal)
    val fadeOutSpec = motion<Float>(Motion.fast)
    val slideInSpec = motion<IntOffset>(Motion.normal)
    val slideOutSpec = motion<IntOffset>(Motion.fast)
    val spec: AnimatedContentTransitionScope<S>.() -> ContentTransform = {
        if (reduced) {
            EnterTransition.None togetherWith ExitTransition.None
        } else {
            val direction = (if (forward(initialState, targetState)) 1 else -1) * flip
            (fadeIn(fadeInSpec) + slideInHorizontally(slideInSpec) { it / SHIFT * direction }) togetherWith (fadeOut(fadeOutSpec) + slideOutHorizontally(slideOutSpec) { -it / SHIFT * direction })
        }
    }
    AnimatedContent(target, modifier, spec, label = "axis") { content(it) }
}

private const val PRESSED_SCALE = 0.97f
private const val SHIFT = 12
