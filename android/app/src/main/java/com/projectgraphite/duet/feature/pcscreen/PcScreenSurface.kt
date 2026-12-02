package com.projectgraphite.duet.feature.pcscreen

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Matrix
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.animation.ValueAnimator
import android.graphics.SurfaceTexture
import android.os.SystemClock
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.Surface
import android.view.TextureView
import android.view.View
import android.view.ViewConfiguration
import android.view.animation.PathInterpolator
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.FrameLayout
import android.widget.OverScroller
import kotlin.math.abs
import kotlin.math.hypot
import kotlin.math.roundToInt

internal class PcScreenSurface(
    context: Context,
    onSurface: (Surface?) -> Unit,
    private val input: PcGestureSink,
    private val keyboard: (Boolean) -> Unit,
    private val text: (String) -> Unit,
    private val key: (String) -> Unit,
    private val physical: (KeyEvent) -> Boolean,
) : FrameLayout(context), PcGestureOutput {
    private val video = TextureView(context)
    private val cover = View(context)
    private val transform = Matrix()
    private val drawn = RectF()
    private val density = resources.displayMetrics.density
    private val configuration = ViewConfiguration.get(context)
    private val viewport = PcScreenViewport()
    private val touch = PcScreenGestures(viewport, configuration.scaledTouchSlop.toFloat(), 32 * density, 16 * density, 40 * density, this, 48 * density)
    private val scroller = OverScroller(context)
    private val longPress = Runnable { touch.longPress() }
    private var format: PcScreenOpen? = null
    private var target: Surface? = null
    private var shape: PcCursorShape? = null
    private var cursor: Bitmap? = null
    private var showing = false
    private var flingAt = 0L
    private var flingX = 0
    private var flingY = 0
    private var automaticFraming = true
    private var animator: ValueAnimator? = null
    val framing get() = PcFramingInfo(viewport.zoom, pcFillZoom(width.toFloat(), height.toFloat(), viewport.fitPictureWidth, viewport.fitPictureHeight))
    private val overlay = object : View(context) {
        private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        private val arrow = Path().apply {
            moveTo(0f, 0f)
            lineTo(0f, 17 * density)
            lineTo(4 * density, 13 * density)
            lineTo(7 * density, 19 * density)
            lineTo(9 * density, 18 * density)
            lineTo(6 * density, 12 * density)
            lineTo(12 * density, 12 * density)
            close()
        }

        override fun onDraw(canvas: Canvas) {
            if (!showing || touch.mode != PcInputMode.Trackpad) return
            val x = (viewport.left + viewport.pictureWidth * touch.cursorX).coerceIn(1f, (width - 1f).coerceAtLeast(1f))
            val y = (viewport.top + viewport.pictureHeight * touch.cursorY).coerceIn(1f, (height - 1f).coerceAtLeast(1f))
            canvas.save()
            canvas.translate(x, y)
            if (touch.held) {
                paint.color = 0x40E8E8EA
                paint.style = Paint.Style.FILL
                canvas.drawCircle(0f, 0f, 14 * density, paint)
            }
            val bitmap = cursor
            val hotspot = shape
            if (bitmap != null && hotspot != null) {
                canvas.drawBitmap(bitmap, -hotspot.hotX.toFloat(), -hotspot.hotY.toFloat(), null)
            } else {
                paint.style = Paint.Style.FILL
                paint.color = Color.WHITE
                canvas.drawPath(arrow, paint)
                paint.style = Paint.Style.STROKE
                paint.strokeWidth = density
                paint.color = Color.BLACK
                canvas.drawPath(arrow, paint)
            }
            canvas.restore()
        }
    }

    init {
        isFocusableInTouchMode = true
        contentDescription = "Remote desktop"
        setBackgroundColor(Color.BLACK)
        video.setOpaque(false)
        addView(video, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))
        cover.setBackgroundColor(Color.BLACK)
        addView(cover, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))
        addView(overlay, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))
        video.surfaceTextureListener = object : TextureView.SurfaceTextureListener {
            override fun onSurfaceTextureAvailable(texture: SurfaceTexture, width: Int, height: Int) {
                target = Surface(texture).also(onSurface)
            }
            override fun onSurfaceTextureSizeChanged(texture: SurfaceTexture, width: Int, height: Int) = Unit
            override fun onSurfaceTextureUpdated(texture: SurfaceTexture) = Unit
            override fun onSurfaceTextureDestroyed(texture: SurfaceTexture): Boolean {
                onSurface(null)
                target?.release()
                target = null
                return true
            }
        }
    }

    fun display(format: PcScreenOpen?, showing: Boolean, mode: PcInputMode, shape: PcCursorShape?) {
        if (this.showing && !showing) stopGesture()
        if (touch.mode != mode) stopGesture()
        this.showing = showing
        if (this.format != format) {
            val previous = this.format
            this.format = format
            if (previous?.monitor != format?.monitor) automaticFraming = true
            if (previous?.monitor != format?.monitor || previous?.width != format?.width || previous?.height != format?.height) resizeViewport()
        }
        if (this.shape !== shape) {
            this.shape = shape
            cursor = shape?.let { Bitmap.createBitmap(it.argb, it.width, it.height, Bitmap.Config.ARGB_8888) }
        }
        touch.mode(mode)
        cover.visibility = if (format != null) GONE else VISIBLE
        overlay.invalidate()
    }

    fun frame(zoom: Float) {
        automaticFraming = false
        animate { viewport.frame(zoom, viewport.x(width / 2f), viewport.y(height / 2f)) }
    }

    fun keyboardInset(inset: Int) {
        viewport.keyboardInset(inset)
    }

    private fun animate(change: () -> Unit) {
        animator?.cancel()
        stopGesture()
        val (fromZoom, fromLeft, fromTop) = Triple(viewport.zoom, viewport.left, viewport.top)
        change()
        val (toZoom, toLeft, toTop) = Triple(viewport.zoom, viewport.left, viewport.top)
        if (!ValueAnimator.areAnimatorsEnabled()) {
            redraw()
            return
        }
        viewport.set(fromZoom, fromLeft, fromTop)
        animator = ValueAnimator.ofFloat(0f, 1f).apply {
            duration = 200
            interpolator = PathInterpolator(0.2f, 0f, 0f, 1f)
            addUpdateListener {
                val t = it.animatedFraction
                viewport.set(fromZoom + (toZoom - fromZoom) * t, fromLeft + (toLeft - fromLeft) * t, fromTop + (toTop - fromTop) * t)
                redraw()
            }
            start()
        }
    }

    override fun onSizeChanged(w: Int, h: Int, oldw: Int, oldh: Int) {
        super.onSizeChanged(w, h, oldw, oldh)
        resizeViewport()
    }

    private fun resizeViewport() {
        stopGesture()
        val picture = format ?: return
        if (width <= 0 || height <= 0) return
        animator?.cancel()
        viewport.resize(width, height, picture.width, picture.height)
        if (automaticFraming) {
            viewport.frame(pcDefaultZoom(width.toFloat(), height.toFloat(), viewport.fitPictureWidth, viewport.fitPictureHeight), 0.5f, 0.5f)
        }
        redraw()
    }

    override fun redraw() {
        if (viewport.width > 0 && viewport.height > 0) {
            val x = viewport.pictureWidth / viewport.width
            val y = viewport.pictureHeight / viewport.height
            if (drawn.left != viewport.left || drawn.top != viewport.top || drawn.right != x || drawn.bottom != y) {
                drawn.set(viewport.left, viewport.top, x, y)
                transform.setScale(x, y)
                transform.postTranslate(viewport.left, viewport.top)
                video.setTransform(transform)
            }
        }
        overlay.invalidate()
    }

    private fun stopGesture() {
        removeCallbacks(longPress)
        scroller.forceFinished(true)
        touch.cancel()
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (!showing || viewport.width == 0 || viewport.height == 0) return false
        val count = event.pointerCount
        var x = event.x
        var y = event.y
        var span = 0f
        if (count > 1) {
            if (count == 2) span = hypot(x - event.getX(1), y - event.getY(1))
            for (index in 1 until count) {
                x += event.getX(index)
                y += event.getY(index)
            }
            x /= count
            y /= count
        }
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                animator?.cancel()
                scroller.forceFinished(true)
                touch.down(x, y)
                postDelayed(longPress, ViewConfiguration.getLongPressTimeout().toLong())
            }
            MotionEvent.ACTION_POINTER_DOWN -> {
                removeCallbacks(longPress)
                touch.addFinger(count, x, y, span, event.eventTime)
            }
            MotionEvent.ACTION_MOVE -> {
                val zoom = viewport.zoom
                val left = viewport.left
                val top = viewport.top
                touch.move(x, y, span, event.eventTime)
                if (count == 2 && (zoom != viewport.zoom || left != viewport.left || top != viewport.top)) automaticFraming = false
            }
            MotionEvent.ACTION_POINTER_UP, MotionEvent.ACTION_UP -> {
                removeCallbacks(longPress)
                touch.lift(x, y, event.eventTime)
                if (event.actionMasked == MotionEvent.ACTION_UP) performClick()
            }
            MotionEvent.ACTION_CANCEL -> stopGesture()
        }
        return true
    }

    override fun fling(vx: Float, vy: Float) {
        if (maxOf(abs(vx), abs(vy)) < configuration.scaledMinimumFlingVelocity) return
        val max = configuration.scaledMaximumFlingVelocity.toFloat()
        flingAt = SystemClock.uptimeMillis()
        flingX = 0
        flingY = 0
        scroller.fling(0, 0, vx.coerceIn(-max, max).roundToInt(), vy.coerceIn(-max, max).roundToInt(),
            Int.MIN_VALUE, Int.MAX_VALUE, Int.MIN_VALUE, Int.MAX_VALUE)
        postInvalidateOnAnimation()
    }

    override fun pointer(action: String, button: String, x: Float, y: Float) = input.send(action, button, x, y, 0f, 0f)

    override fun scroll(x: Float, y: Float, dx: Float, dy: Float) = input.send(null, "left", x, y, dx, dy)

    override fun keyboard(up: Boolean) = keyboard.invoke(up)

    override fun computeScroll() {
        if (!scroller.computeScrollOffset()) return
        if (SystemClock.uptimeMillis() - flingAt >= 250L) {
            scroller.forceFinished(true)
            return
        }
        touch.scrollBy((scroller.currX - flingX).toFloat(), (scroller.currY - flingY).toFloat())
        flingX = scroller.currX
        flingY = scroller.currY
        postInvalidateOnAnimation()
    }

    override fun performClick(): Boolean = super.performClick()

    fun showKeyboard() {
        requestFocus()
        context.getSystemService(InputMethodManager::class.java).showSoftInput(this, InputMethodManager.SHOW_IMPLICIT)
    }

    fun hideKeyboard() {
        windowToken?.let { context.getSystemService(InputMethodManager::class.java).hideSoftInputFromWindow(it, 0) }
        clearFocus()
    }

    override fun onCheckIsTextEditor() = showing

    override fun onCreateInputConnection(info: EditorInfo): PcScreenInputConnection? {
        if (!showing) return null
        PcScreenInputConnection.configure(info)
        return PcScreenInputConnection(this, text, key, physical)
    }
}
