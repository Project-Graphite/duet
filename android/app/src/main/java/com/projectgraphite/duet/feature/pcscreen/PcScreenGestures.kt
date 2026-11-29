package com.projectgraphite.duet.feature.pcscreen

import kotlin.math.abs
import kotlin.math.hypot

internal data class PcPoint(val x: Float, val y: Float) {
    operator fun plus(other: PcPoint) = PcPoint(x + other.x, y + other.y)
    operator fun minus(other: PcPoint) = PcPoint(x - other.x, y - other.y)
    operator fun times(factor: Float) = PcPoint(x * factor, y * factor)
    fun distance(other: PcPoint) = hypot(x - other.x, y - other.y)
}

internal class PcScreenViewport(val width: Int, val height: Int, videoWidth: Int, videoHeight: Int) {
    private val fit = minOf(width.toFloat() / videoWidth, height.toFloat() / videoHeight)
    private val fitWidth = videoWidth * fit
    private val fitHeight = videoHeight * fit
    var zoom = 1f
        private set
    var origin = PcPoint((width - fitWidth) / 2, (height - fitHeight) / 2)
        private set
    val pictureWidth get() = fitWidth * zoom
    val pictureHeight get() = fitHeight * zoom

    fun locate(point: PcPoint, clamp: Boolean = false): PcPoint? {
        if (pictureWidth <= 0f || pictureHeight <= 0f) return null
        val x = (point.x - origin.x) / pictureWidth
        val y = (point.y - origin.y) / pictureHeight
        if (!clamp && (x !in 0f..1f || y !in 0f..1f)) return null
        return PcPoint(x.coerceIn(0f, 1f), y.coerceIn(0f, 1f))
    }

    fun transform(from: PcPoint, to: PcPoint, scale: Float = 1f) {
        val previous = zoom
        zoom = (zoom * scale).coerceIn(1f, 5f)
        val next = to - (from - origin) * (zoom / previous)
        origin = PcPoint(
            if (pictureWidth <= width) (width - pictureWidth) / 2 else next.x.coerceIn(width - pictureWidth, 0f),
            if (pictureHeight <= height) (height - pictureHeight) / 2 else next.y.coerceIn(height - pictureHeight, 0f),
        )
    }
}

internal class PcScreenGestures(
    private val viewport: PcScreenViewport,
    private val slop: Float,
    private val detent: Float,
    private val pointer: (PcPointer) -> Unit,
    private val scroll: (PcScroll) -> Unit,
    private val changed: () -> Unit,
) {
    var pan = false
    private var initial: PcPoint? = null
    private var last: PcPoint? = null
    private var pointerAt: PcPoint? = null
    private var drag = false
    private var held = false
    private var moved = false
    private var lastMove = Long.MIN_VALUE
    private var multi: PcPoint? = null
    private var spanStart = 0f
    private var spanLast = 0f
    private var zooming = false
    private var wheel = PcPoint(0f, 0f)

    fun down(point: PcPoint) {
        cancel()
        initial = point
        last = point
        pointerAt = viewport.locate(point)
    }

    fun move(point: PcPoint, time: Long) {
        val down = initial ?: return
        val previous = last ?: return
        if (!moved && point.distance(down) <= slop) return
        moved = true
        last = point
        if (pan) {
            viewport.transform(previous, point)
            changed()
        } else if (!held && pointerAt != null) {
            if (!drag) {
                emit("down", "left", checkNotNull(pointerAt))
                drag = true
            }
            if (lastMove == Long.MIN_VALUE || time - lastMove >= 16) {
                viewport.locate(point, clamp = true)?.let { emit("move", "left", it) }
                lastMove = time
            }
        }
    }

    fun longPress() {
        if (initial == null || moved || pan || held) return
        pointerAt?.let {
            click("right", it)
            held = true
        }
    }

    fun up(point: PcPoint) {
        if (drag) viewport.locate(point, clamp = true)?.let { emit("up", "left", it) }
        else if (initial?.distance(point)?.let { it <= slop } == true && pointerAt != null && !pan && !moved && !held) {
            viewport.locate(point)?.let { click("left", it) }
        }
        drag = false
        cancel()
    }

    fun beginMulti(focus: PcPoint, span: Float) {
        cancel()
        multi = focus
        spanStart = span
        spanLast = span
    }

    fun moveMulti(focus: PcPoint, span: Float) {
        val previous = multi ?: return
        multi = focus
        if (!zooming && abs(span - spanStart) > slop) {
            zooming = true
            spanLast = spanStart
        }
        if (zooming || pan) {
            viewport.transform(previous, focus, if (zooming && spanLast > 0f) span / spanLast else 1f)
            spanLast = span
            changed()
        } else {
            wheel += previous - focus
            val dx = (wheel.x / detent).toInt().coerceIn(-10, 10)
            val dy = (wheel.y / detent).toInt().coerceIn(-10, 10)
            if (dx != 0 || dy != 0) {
                viewport.locate(focus)?.let { scroll(PcScroll(it.x, it.y, dx, dy)) }
                wheel -= PcPoint(dx * detent, dy * detent)
            }
        }
    }

    fun cancel() {
        if (drag) viewport.locate(checkNotNull(last), clamp = true)?.let { emit("cancel", "left", it) }
        initial = null
        last = null
        pointerAt = null
        drag = false
        held = false
        moved = false
        lastMove = Long.MIN_VALUE
        multi = null
        zooming = false
        wheel = PcPoint(0f, 0f)
    }

    private fun click(button: String, point: PcPoint) {
        emit("down", button, point)
        emit("up", button, point)
    }

    private fun emit(action: String, button: String, point: PcPoint) = pointer(PcPointer(action, button, point.x, point.y))
}
