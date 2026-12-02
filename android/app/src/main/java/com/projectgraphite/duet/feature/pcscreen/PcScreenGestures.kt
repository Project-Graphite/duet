package com.projectgraphite.duet.feature.pcscreen

import kotlin.math.abs
import kotlin.math.hypot

internal enum class PcInputMode(val label: String) { Trackpad("Trackpad"), Touch("Touch") }

internal class PcScreenViewport {
    var width = 0
        private set
    var height = 0
        private set
    var bottomInset = 0
        private set
    private var fitWidth = 0f
    private var fitHeight = 0f
    private var keyboardRestore: Triple<Float, Float, Float>? = null
    var zoom = 1f
        private set
    var left = 0f
        private set
    var top = 0f
        private set
    val pictureWidth get() = fitWidth * zoom
    val pictureHeight get() = fitHeight * zoom
    val visibleHeight get() = height - bottomInset
    val fitPictureWidth get() = fitWidth
    val fitPictureHeight get() = fitHeight

    fun resize(width: Int, height: Int, videoWidth: Int, videoHeight: Int) {
        val x = if (pictureWidth == 0f) 0.5f else (this.width / 2f - left) / pictureWidth
        val y = if (pictureHeight == 0f) 0.5f else (visibleHeight / 2f - top) / pictureHeight
        this.width = width
        this.height = height
        bottomInset = bottomInset.coerceAtMost(height)
        val fit = minOf(width.toFloat() / videoWidth, height.toFloat() / videoHeight)
        fitWidth = videoWidth * fit
        fitHeight = videoHeight * fit
        position(width / 2f - x * pictureWidth, visibleHeight / 2f - y * pictureHeight)
    }

    fun x(local: Float) = ((local - left) / pictureWidth).coerceIn(0f, 1f)
    fun y(local: Float) = ((local - top) / pictureHeight).coerceIn(0f, 1f)
    fun contains(x: Float, y: Float) = x >= left && y >= top && x <= left + pictureWidth && y <= top + pictureHeight

    fun fit() {
        zoom = 1f
        position(0f, 0f)
    }

    fun frame(zoom: Float, x: Float, y: Float) {
        keyboardRestore = null
        this.zoom = zoom.coerceIn(1f, 5f)
        position(width / 2f - x * pictureWidth, visibleHeight / 2f - y * pictureHeight)
    }

    fun set(zoom: Float, left: Float, top: Float) {
        this.zoom = zoom.coerceIn(1f, 5f)
        position(left, top)
    }

    fun transform(fromX: Float, fromY: Float, toX: Float, toY: Float, scale: Float) {
        val previous = zoom
        zoom = (zoom * scale).coerceIn(1f, 5f)
        position(toX - (fromX - left) * zoom / previous, toY - (fromY - top) * zoom / previous)
    }

    fun follow(x: Float, y: Float, margin: Float = 0f) {
        val inset = minOf(margin, width / 2f, visibleHeight / 2f)
        val screenX = left + x * pictureWidth
        val screenY = top + y * pictureHeight
        position(left + screenX.coerceIn(inset, width - inset) - screenX,
            top + screenY.coerceIn(inset, visibleHeight - inset) - screenY)
    }

    fun openKeyboard(inset: Int, x: Float, y: Float, margin: Float) {
        if (keyboardRestore == null) {
            keyboardRestore = Triple(zoom, left, top)
            if (width > height && zoom < KEYBOARD_MIN_ZOOM) {
                val screenX = left + x * pictureWidth
                val screenY = top + y * pictureHeight
                transform(screenX, screenY, screenX, screenY, KEYBOARD_MIN_ZOOM / zoom)
            }
        }
        bottomInset = inset.coerceIn(0, height)
        follow(x, y, margin)
    }

    fun closeKeyboard() {
        bottomInset = 0
        val (previousZoom, previousLeft, previousTop) = keyboardRestore ?: return
        keyboardRestore = null
        set(previousZoom, previousLeft, previousTop)
    }

    private fun position(x: Float, y: Float) {
        left = if (pictureWidth <= width) (width - pictureWidth) / 2 else x.coerceIn(width - pictureWidth, 0f)
        top = if (pictureHeight <= visibleHeight) (visibleHeight - pictureHeight) / 2 else y.coerceIn(visibleHeight - pictureHeight, 0f)
    }

    companion object {
        const val KEYBOARD_MIN_ZOOM = 1.25f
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
    private val followMargin: Float = 0f,
) {
    var mode = PcInputMode.Trackpad
        private set
    var cursorX = 0.5f
        private set
    var cursorY = 0.5f
        private set
    var held = false
        private set
    private var fingers = 0
    private var blocked = false
    private var moved = false
    private var consumed = false
    private var touchStartedInPicture = false
    private var startedAtEdge = false
    private var unsentMove = false
    private var downX = 0f
    private var downY = 0f
    private var lastX = 0f
    private var lastY = 0f
    private var lastTime = 0L
    private var lastMove = Long.MIN_VALUE
    private var drag = false
    private var spanStart = 0f
    private var spanLast = 0f
    private var pair = PairGesture.Pending
    private var velocityX = 0f
    private var velocityY = 0f

    private enum class PairGesture { Pending, Scroll, Zoom }

    fun mode(next: PcInputMode) {
        if (mode == next) return
        cancel()
        mode = next
        follow()
    }

    fun follow() {
        if (mode == PcInputMode.Trackpad) view.follow(cursorX, cursorY, followMargin)
        output.redraw()
    }

    fun down(x: Float, y: Float) {
        cancel()
        startedAtEdge = x < edge || y < edge || x >= view.width - edge || y >= view.height - edge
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
        spanStart = span
        spanLast = span
        pair = PairGesture.Pending
        velocityX = 0f
        velocityY = 0f
        start(x, y, time)
        output.redraw()
    }

    private fun start(x: Float, y: Float, time: Long) {
        downX = x
        downY = y
        lastX = x
        lastY = y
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
            1 -> movePointer(x, y, time)
            2 -> movePair(x, y, span, time)
            3 -> {
                if (mode != PcInputMode.Trackpad) return
                val dy = y - downY
                moved = moved || hypot(x - downX, dy) > slop
                if (!consumed && abs(dy) >= swipe && abs(dy) > abs(x - downX)) {
                    consumed = true
                    output.keyboard(dy < 0)
                }
            }
        }
    }

    private fun movePointer(x: Float, y: Float, time: Long) {
        if (consumed || !moved && !drag && hypot(x - downX, y - downY) <= slop) return
        moved = true
        if (mode == PcInputMode.Trackpad) {
            cursorX = (cursorX + (x - lastX) / view.pictureWidth).coerceIn(0f, 1f)
            cursorY = (cursorY + (y - lastY) / view.pictureHeight).coerceIn(0f, 1f)
            follow()
        } else {
            if (!touchStartedInPicture) return
            if (!drag) {
                output.pointer("down", "left", view.x(downX), view.y(downY))
                drag = true
            }
        }
        lastX = x
        lastY = y
        if (lastMove == Long.MIN_VALUE || time - lastMove >= 9) {
            pointer("move", "left", x, y)
            lastMove = time
            unsentMove = false
        } else {
            unsentMove = true
        }
    }

    private fun movePair(x: Float, y: Float, span: Float, time: Long) {
        if (pair == PairGesture.Pending) {
            pair = when {
                abs(span - spanStart) > slop -> PairGesture.Zoom
                hypot(x - downX, y - downY) > slop -> if (mode == PcInputMode.Touch) PairGesture.Zoom else PairGesture.Scroll
                else -> return
            }
            moved = true
        }
        if (pair == PairGesture.Scroll && abs(span - spanStart) > slop * 2) {
            pair = PairGesture.Zoom
            spanLast = spanStart
        }
        if (pair == PairGesture.Zoom) {
            view.transform(lastX, lastY, x, y, if (spanLast > 0f && span > 0f) span / spanLast else 1f)
            output.redraw()
        } else {
            scrollBy(x - lastX, y - lastY)
            val elapsed = time - lastTime
            if (elapsed > 0) {
                velocityX = (x - lastX) * 1000f / elapsed
                velocityY = (y - lastY) * 1000f / elapsed
            }
        }
        spanLast = span
        lastX = x
        lastY = y
        lastTime = time
    }

    fun scrollBy(dx: Float, dy: Float) {
        if (dx != 0f || dy != 0f) output.scroll(cursorX, cursorY, -dx / detent, -dy / detent)
    }

    fun longPress() {
        if (blocked || fingers != 1 || moved || held || consumed) return
        if (mode == PcInputMode.Trackpad) {
            held = true
            drag = true
            output.redraw()
            pointer("down", "left", lastX, lastY)
        } else if (touchStartedInPicture) {
            consumed = true
            click("right", lastX, lastY)
        }
    }

    fun lift(x: Float, y: Float, time: Long) {
        if (!blocked) {
            when (fingers) {
                1 -> {
                    if (drag) {
                        if (mode == PcInputMode.Trackpad && (x != lastX || y != lastY)) movePointer(x, y, time)
                        pointer("up", "left", x, y)
                        drag = false
                    } else if (unsentMove) {
                        pointer("move", "left", x, y)
                    } else if (!consumed && !moved && hypot(x - downX, y - downY) <= slop &&
                        (mode == PcInputMode.Trackpad || touchStartedInPicture && view.contains(x, y))) {
                        click("left", x, y)
                    }
                }
                2 -> {
                    if (!moved && hypot(x - downX, y - downY) <= slop &&
                        (mode == PcInputMode.Trackpad || view.contains(x, y))) click("right", x, y)
                    if (pair == PairGesture.Scroll && time - lastTime <= 80) output.fling(velocityX, velocityY)
                }
                3 -> {
                    if (mode == PcInputMode.Trackpad && !moved && !consumed && hypot(x - downX, y - downY) <= slop)
                        click("middle", x, y)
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
        pointer("cancel", "left", lastX, lastY)
    }

    private fun click(button: String, x: Float, y: Float) {
        pointer("down", button, x, y)
        pointer("up", button, x, y)
    }

    private fun pointer(action: String, button: String, x: Float, y: Float) {
        if (mode == PcInputMode.Trackpad) output.pointer(action, button, cursorX, cursorY)
        else output.pointer(action, button, view.x(x), view.y(y))
    }
}
