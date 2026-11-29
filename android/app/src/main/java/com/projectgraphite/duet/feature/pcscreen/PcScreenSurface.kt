package com.projectgraphite.duet.feature.pcscreen

import android.content.Context
import android.graphics.Color
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.Surface
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.ViewConfiguration
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.FrameLayout

internal class PcScreenSurface(
    context: Context,
    onSurface: (Surface?) -> Unit,
    private val pointer: (PcPointer) -> Unit,
    private val scroll: (PcScroll) -> Unit,
    private val text: (String) -> Unit,
    private val key: (String) -> Unit,
    private val physical: (KeyEvent) -> Boolean,
) : FrameLayout(context) {
    private val video = SurfaceView(context)
    private val cover = View(context)
    private val slop = ViewConfiguration.get(context).scaledTouchSlop.toFloat()
    private val detent = 32 * resources.displayMetrics.density
    private var format: PcScreenOpen? = null
    private var viewport: PcScreenViewport? = null
    private var gestures: PcScreenGestures? = null
    private val longPress = Runnable { gestures?.longPress() }
    private var multiple = false
    private var showing = false
    var pan = false
        set(value) {
            if (field == value) return
            removeCallbacks(longPress)
            gestures?.cancel()
            gestures?.pan = value
            field = value
        }

    init {
        isFocusableInTouchMode = true
        setBackgroundColor(Color.BLACK)
        addView(video, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))
        cover.setBackgroundColor(Color.BLACK)
        addView(cover, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))
        video.pivotX = 0f
        video.pivotY = 0f
        video.holder.addCallback(object : SurfaceHolder.Callback {
            override fun surfaceCreated(holder: SurfaceHolder) = onSurface(holder.surface)
            override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) = Unit
            override fun surfaceDestroyed(holder: SurfaceHolder) = onSurface(null)
        })
    }

    fun display(format: PcScreenOpen?, showing: Boolean) {
        if (this.format != format) {
            this.format = format
            resetViewport()
        }
        this.showing = showing
        cover.visibility = if (showing) GONE else VISIBLE
    }

    override fun onSizeChanged(w: Int, h: Int, oldw: Int, oldh: Int) {
        super.onSizeChanged(w, h, oldw, oldh)
        resetViewport()
    }

    private fun resetViewport() {
        removeCallbacks(longPress)
        gestures?.cancel()
        viewport = format?.takeIf { width > 0 && height > 0 }?.let { PcScreenViewport(width, height, it.width, it.height) }
        gestures = viewport?.let { PcScreenGestures(it, slop, detent, pointer, scroll, ::positionVideo).apply { pan = this@PcScreenSurface.pan } }
        positionVideo()
    }

    private fun positionVideo() {
        val picture = viewport ?: return
        video.translationX = picture.origin.x
        video.translationY = picture.origin.y
        video.scaleX = picture.pictureWidth / picture.width
        video.scaleY = picture.pictureHeight / picture.height
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        val touch = gestures?.takeIf { showing } ?: return false
        val point = PcPoint(event.x, event.y)
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                multiple = false
                touch.down(point)
                postDelayed(longPress, ViewConfiguration.getLongPressTimeout().toLong())
            }
            MotionEvent.ACTION_POINTER_DOWN -> {
                multiple = true
                removeCallbacks(longPress)
                if (event.pointerCount == 2) {
                    val other = PcPoint(event.getX(1), event.getY(1))
                    touch.beginMulti((point + other) * 0.5f, point.distance(other))
                } else touch.cancel()
            }
            MotionEvent.ACTION_MOVE -> {
                if (!multiple) touch.move(point, event.eventTime)
                else if (event.pointerCount == 2) {
                    val other = PcPoint(event.getX(1), event.getY(1))
                    touch.moveMulti((point + other) * 0.5f, point.distance(other))
                }
            }
            MotionEvent.ACTION_POINTER_UP -> {
                touch.cancel()
                if (event.pointerCount == 3) {
                    val remaining = (0 until event.pointerCount).filter { it != event.actionIndex }
                        .map { PcPoint(event.getX(it), event.getY(it)) }
                    touch.beginMulti((remaining[0] + remaining[1]) * 0.5f, remaining[0].distance(remaining[1]))
                }
            }
            MotionEvent.ACTION_UP -> {
                removeCallbacks(longPress)
                touch.up(point)
                performClick()
            }
            MotionEvent.ACTION_CANCEL -> {
                removeCallbacks(longPress)
                touch.cancel()
            }
        }
        return true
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
