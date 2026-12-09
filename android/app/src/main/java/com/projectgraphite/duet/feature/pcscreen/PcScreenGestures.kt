package com.projectgraphite.duet.feature.pcscreen

import androidx.annotation.StringRes
import com.projectgraphite.duet.R
import kotlin.math.abs
import kotlin.math.hypot

internal enum class PcInputMode(@StringRes val label: Int) { Trackpad(R.string.pcscreen_trackpad), Touch(R.string.pcscreen_touch) }

internal class PcRegion(val left: Float, val top: Float, val right: Float, val bottom: Float) {
    val width get() = right - left
    val height get() = bottom - top
    val centerX get() = (left + right) / 2
    val centerY get() = (top + bottom) / 2

    fun contains(x: Float, y: Float) = x in left..right && y in top..bottom
}

internal val PC_WHOLE_PICTURE = PcRegion(0f, 0f, 1f, 1f)

internal class PcScreenViewport {
    var width = 0
        private set
    var height = 0
        private set
    var bottomInset = 0
        private set
    private var fitWidth = 0f
    private var fitHeight = 0f
    var zoom = 1f
        private set
    var left = 0f
        private set
    var top = 0f
        private set
    var regions = listOf(PC_WHOLE_PICTURE)
        private set
    val pictureWidth get() = fitWidth * zoom
    val pictureHeight get() = fitHeight * zoom
    val visibleHeight get() = height - bottomInset
    val fitPictureWidth get() = fitWidth
    val fitPictureHeight get() = fitHeight
    val maxZoom get() = 5f * regions.maxOf(::fitZoom)

    fun resize(width: Int, height: Int, videoWidth: Int, videoHeight: Int) {
        val x = if (pictureWidth == 0f) 0.5f else (this.width / 2f - left) / pictureWidth
        val y = if (pictureHeight == 0f) 0.5f else (this.height / 2f - top) / pictureHeight
        this.width = width
        this.height = height
        bottomInset = bottomInset.coerceAtMost(height)
        val fit = minOf(width.toFloat() / videoWidth, height.toFloat() / videoHeight)
        fitWidth = videoWidth * fit
        fitHeight = videoHeight * fit
        zoom = zoom.coerceIn(1f, maxZoom)
        position(width / 2f - x * pictureWidth, height / 2f - y * pictureHeight)
    }

    fun show(displays: List<PcRegion>) {
        regions = displays.ifEmpty { listOf(PC_WHOLE_PICTURE) }
    }

    fun fitZoom(region: PcRegion) =
        if (fitWidth <= 0f || fitHeight <= 0f) 1f else minOf(width / (fitWidth * region.width), height / (fitHeight * region.height))

    fun regionAt(x: Float, y: Float) = regions.firstOrNull { it.contains(x, y) }

    fun confine(x: Float, y: Float, into: (Float, Float) -> Unit) {
        var nearest = Float.MAX_VALUE
        var nearestX = x
        var nearestY = y
        for (region in regions) {
            val insideX = x.coerceIn(region.left, region.right)
            val insideY = y.coerceIn(region.top, region.bottom)
            val distance = hypot((insideX - x) * fitWidth, (insideY - y) * fitHeight)
            if (distance < nearest) {
                nearest = distance
                nearestX = insideX
                nearestY = insideY
            }
        }
        into(nearestX, nearestY)
    }

    fun x(local: Float) = ((local - left) / pictureWidth).coerceIn(0f, 1f)
    fun y(local: Float) = ((local - top) / pictureHeight).coerceIn(0f, 1f)
    fun contains(x: Float, y: Float) = x >= left && y >= top && x <= left + pictureWidth && y <= top + pictureHeight

    fun fit() {
        zoom = 1f
        position(0f, 0f)
    }

    fun frame(zoom: Float, x: Float, y: Float) {
        this.zoom = zoom.coerceIn(1f, maxZoom)
        position(width / 2f - x * pictureWidth, height / 2f - y * pictureHeight)
    }

    fun set(zoom: Float, left: Float, top: Float) {
        this.zoom = zoom.coerceIn(1f, maxZoom)
        position(left, top)
    }

    fun transform(fromX: Float, fromY: Float, toX: Float, toY: Float, scale: Float) {
        val previous = zoom
        zoom = (zoom * scale).coerceIn(1f, maxZoom)
        position(toX - (fromX - left) * zoom / previous, toY - (fromY - top) * zoom / previous)
    }

    fun follow(x: Float, y: Float, margin: Float = 0f) {
        val insetX = minOf(margin, width / 2f)
        val insetY = minOf(margin, visibleHeight / 2f)
        val screenX = left + x * pictureWidth
        val screenY = top + y * pictureHeight
        position(left + screenX.coerceIn(insetX, width - insetX) - screenX,
            top + screenY.coerceIn(insetY, visibleHeight - insetY) - screenY)
    }

    fun keyboardInset(inset: Int) {
        bottomInset = inset.coerceIn(0, height)
    }

    private fun position(x: Float, y: Float) {
        left = if (pictureWidth <= width) (width - pictureWidth) / 2 else x.coerceIn(width - pictureWidth, 0f)
        top = if (pictureHeight <= height) (height - pictureHeight) / 2 else y.coerceIn(height - pictureHeight, 0f)
    }
}

internal fun interface PcGestureSink {
    fun send(action: String?, button: String, x: Float, y: Float, dx: Float, dy: Float)
}

internal interface PcGestureOutput {
    fun pointer(action: String, button: String, x: Float, y: Float)
    fun scroll(x: Float, y: Float, dx: Float, dy: Float)
    fun fling(vx: Float, vy: Float)
    fun keyboard(up: Boolean)
    fun redraw()
}

internal class PcScreenGestures(
    private val view: PcScreenViewport,
    private val slop: Float,
    private val detent: Float,
    private val edge: Float,
    private val swipe: Float,
    private val output: PcGestureOutput,
) {
    var mode = PcInputMode.Trackpad
        private set
    var cursorX = 0.5f
        private set
    var cursorY = 0.5f
        private set
    var held = false
        private set
    var touchX = 0f
        private set
    var touchY = 0f
        private set
    val coastMillis get() = if (coasting == Coast.Pan) Long.MAX_VALUE else 250L
    private var fingers = 0
    private var blocked = false
    private var moved = false
    private var consumed = false
    private var touchStartedInPicture = false
    private var startedAtEdge = false
    private var unsentMove = false
    private var downX = 0f
    private var downY = 0f
    private var lastTime = 0L
    private var lastMove = Long.MIN_VALUE
    private var drag = false
    private var spanStart = 0f
    private var spanLast = 0f
    private var pair = PairGesture.Pending
    private var coasting = Coast.Scroll
    private var velocityX = 0f
    private var velocityY = 0f

    private enum class PairGesture { Pending, Scroll, Zoom }

    private enum class Coast { Scroll, Cursor, Pan }

    fun mode(next: PcInputMode) {
        if (mode == next) return
        cancel()
        mode = next
        follow()
    }

    fun follow() {
        if (mode == PcInputMode.Trackpad) view.follow(cursorX, cursorY, Float.MAX_VALUE)
        output.redraw()
    }

    fun place(x: Float, y: Float) {
        view.confine(x, y) { insideX, insideY ->
            cursorX = insideX
            cursorY = insideY
        }
        if (mode == PcInputMode.Trackpad) output.pointer("move", "left", cursorX, cursorY)
    }

    fun down(x: Float, y: Float) {
        cancel()
        startedAtEdge = atEdge(x, y)
        fingers = 1
        touchStartedInPicture = view.contains(x, y)
        start(x, y, 0)
    }

    fun addFinger(count: Int, x: Float, y: Float, span: Float, time: Long) {
        if (blocked || fingers == 0) return
        val cancelledDrag = drag
        releaseDrag()
        fingers = count
        if (count > 3) {
            blocked = true
            return
        }
        held = false
        moved = cancelledDrag
        startedAtEdge = atEdge(x, y)
        spanStart = span
        spanLast = span
        pair = PairGesture.Pending
        velocityX = 0f
        velocityY = 0f
        start(x, y, time)
        output.redraw()
    }

    private fun atEdge(x: Float, y: Float) = x < edge || y < edge || x >= view.width - edge || y >= view.height - edge

    private fun start(x: Float, y: Float, time: Long) {
        downX = x
        downY = y
        touchX = x
        touchY = y
        lastTime = time
    }

    fun move(x: Float, y: Float, span: Float, time: Long) {
        if (blocked) return
        if (startedAtEdge && hypot(x - downX, y - downY) > slop) {
            releaseDrag()
            blocked = true
            return
        }
        when (fingers) {
            1 -> moveOne(x, y, time)
            2 -> movePair(x, y, span, time)
            3 -> {
                val dy = y - downY
                moved = moved || hypot(x - downX, dy) > slop
                if (!consumed && abs(dy) >= swipe && abs(dy) > abs(x - downX)) {
                    consumed = true
                    output.keyboard(dy < 0)
                }
            }
        }
    }

    private fun moveOne(x: Float, y: Float, time: Long) {
        if (consumed || !moved && !drag && hypot(x - downX, y - downY) <= slop) return
        moved = true
        val dx = x - touchX
        val dy = y - touchY
        track(dx, dy, time)
        touchX = x
        touchY = y
        if (mode == PcInputMode.Touch && !drag) {
            coasting = Coast.Pan
            coast(dx, dy)
            return
        }
        if (mode == PcInputMode.Trackpad) {
            coasting = Coast.Cursor
            shift(dx, dy)
        } else {
            output.redraw()
        }
        if (lastMove == Long.MIN_VALUE || time - lastMove >= 9) {
            pointer("move", "left", x, y)
            lastMove = time
            unsentMove = false
        } else {
            unsentMove = true
        }
    }

    private fun shift(dx: Float, dy: Float) {
        view.confine(cursorX + dx / view.pictureWidth, cursorY + dy / view.pictureHeight) { x, y ->
            cursorX = x
            cursorY = y
        }
        follow()
    }

    private fun track(dx: Float, dy: Float, time: Long) {
        val elapsed = time - lastTime
        if (elapsed > 0) {
            velocityX = dx * 1000f / elapsed
            velocityY = dy * 1000f / elapsed
        }
        lastTime = time
    }

    private fun movePair(x: Float, y: Float, span: Float, time: Long) {
        if (pair == PairGesture.Pending) {
            val spread = abs(span - spanStart)
            val travel = hypot(x - downX, y - downY)
            pair = when {
                spread > 2 * slop && spread > travel -> PairGesture.Zoom
                travel > slop && travel >= spread -> PairGesture.Scroll
                else -> return
            }
            moved = true
            if (pair == PairGesture.Scroll) {
                coasting = Coast.Scroll
                if (mode == PcInputMode.Touch) place(view.x(downX), view.y(downY))
            }
        }
        if (pair == PairGesture.Zoom) {
            val scale = if (spanLast > 0f && span > 0f) span / spanLast else 1f
            if (mode == PcInputMode.Trackpad) {
                val cursorAtX = view.left + cursorX * view.pictureWidth
                val cursorAtY = view.top + cursorY * view.pictureHeight
                view.transform(cursorAtX, cursorAtY, cursorAtX, cursorAtY, scale)
                follow()
            } else {
                view.transform(touchX, touchY, x, y, scale)
                output.redraw()
            }
        } else {
            coast(x - touchX, y - touchY)
            track(x - touchX, y - touchY, time)
        }
        spanLast = span
        touchX = x
        touchY = y
        lastTime = time
    }

    fun coast(dx: Float, dy: Float) {
        if (dx == 0f && dy == 0f) return
        when (coasting) {
            Coast.Scroll -> output.scroll(cursorX, cursorY, -dx / detent, -dy / detent)
            Coast.Cursor -> {
                shift(dx, dy)
                output.pointer("move", "left", cursorX, cursorY)
            }
            Coast.Pan -> {
                view.transform(0f, 0f, dx, dy, 1f)
                output.redraw()
            }
        }
    }

    fun longPress() {
        if (blocked || fingers != 1 || moved || held || consumed) return
        if (mode == PcInputMode.Touch && !touchStartedInPicture) return
        held = true
        drag = true
        output.redraw()
        pointer("down", "left", touchX, touchY)
    }

    fun lift(x: Float, y: Float, time: Long) {
        if (!blocked) {
            when (fingers) {
                1 -> {
                    if (drag) {
                        if (x != touchX || y != touchY) moveOne(x, y, time)
                        pointer("up", "left", x, y)
                        drag = false
                    } else {
                        if (unsentMove) pointer("move", "left", x, y)
                        if (!consumed && !moved && hypot(x - downX, y - downY) <= slop &&
                            (mode == PcInputMode.Trackpad || touchStartedInPicture && view.contains(x, y))) click("left", x, y)
                        else if (moved && time - lastTime <= 80) output.fling(velocityX, velocityY)
                    }
                }
                2 -> {
                    if (!moved && hypot(x - downX, y - downY) <= slop &&
                        (mode == PcInputMode.Trackpad || view.contains(x, y))) click("right", x, y)
                    if (pair == PairGesture.Scroll && time - lastTime <= 80) output.fling(velocityX, velocityY)
                }
                3 -> {
                    if (!moved && !consumed && hypot(x - downX, y - downY) <= slop &&
                        (mode == PcInputMode.Trackpad || view.contains(x, y))) click("middle", x, y)
                }
            }
        }
        cancel()
        blocked = true
    }

    fun cancel() {
        releaseDrag()
        fingers = 0
        blocked = false
        moved = false
        consumed = false
        lastMove = Long.MIN_VALUE
        unsentMove = false
        if (held) {
            held = false
            output.redraw()
        }
    }

    private fun releaseDrag() {
        if (!drag) return
        drag = false
        pointer("cancel", "left", touchX, touchY)
    }

    private fun click(button: String, x: Float, y: Float) {
        if (mode == PcInputMode.Touch) place(view.x(x), view.y(y))
        pointer("down", button, x, y)
        pointer("up", button, x, y)
    }

    private fun pointer(action: String, button: String, x: Float, y: Float) {
        if (mode == PcInputMode.Trackpad) output.pointer(action, button, cursorX, cursorY)
        else output.pointer(action, button, view.x(x), view.y(y))
    }
}
