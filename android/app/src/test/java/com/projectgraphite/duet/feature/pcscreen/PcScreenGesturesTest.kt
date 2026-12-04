package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenGesturesTest {
    private val viewport = PcScreenViewport().apply { resize(100, 100, 200, 100) }
    private val pointers = mutableListOf<PcPointer>()
    private val scrolls = mutableListOf<PcScroll>()
    private val keyboard = mutableListOf<Boolean>()
    private val flings = mutableListOf<Pair<Float, Float>>()
    private val gesture = PcScreenGestures(viewport, 5f, 8f, 8f, 30f, object : PcGestureOutput {
        override fun pointer(action: String, button: String, x: Float, y: Float) {
            pointers += PcPointer(action, button, x, y)
        }

        override fun scroll(x: Float, y: Float, dx: Float, dy: Float) {
            scrolls += PcScroll(x, y, dx, dy)
        }

        override fun fling(vx: Float, vy: Float) {
            flings += vx to vy
        }

        override fun keyboard(up: Boolean) {
            keyboard += up
        }

        override fun redraw() = Unit
    })

    @Test
    fun rejectsLetterboxingAndInvertsZoomAndPan() {
        assertFalse(viewport.contains(50f, 24f))
        assertTrue(viewport.contains(100f, 75f))
        assertEquals(1f, viewport.x(100f), 0f)
        assertEquals(1f, viewport.y(75f), 0f)
        viewport.transform(50f, 50f, 50f, 50f, 2f)
        assertOrigin(-50f, 0f)
        assertEquals(0.25f, viewport.x(0f), 0f)
        assertEquals(0f, viewport.y(0f), 0f)
        viewport.transform(50f, 50f, 250f, -150f, 1f)
        assertOrigin(0f, 0f)
        assertEquals(0.25f, viewport.x(50f), 0f)
        assertEquals(0.5f, viewport.y(50f), 0f)
        assertEquals(1f, viewport.x(300f), 0f)
        assertEquals(0f, viewport.y(-100f), 0f)
    }

    @Test
    fun touchTapClicksOnceAndPressAndHoldDragsUntilLift() {
        gesture.mode(PcInputMode.Touch)
        gesture.down(50f, 20f)
        gesture.lift(50f, 50f, 10)
        gesture.down(50f, 50f)
        gesture.lift(50f, 50f, 20)
        gesture.down(50f, 50f)
        gesture.longPress()
        assertTrue(gesture.held)
        gesture.move(70f, 50f, 0f, 520)
        gesture.lift(70f, 50f, 536)
        assertEquals(listOf("down left", "up left", "down left", "move left", "up left"), actions())
        assertEquals(0.7f, pointers.last().x, 0.0001f)
        assertFalse(gesture.held)
    }

    @Test
    fun touchDragMovesOnlyTheViewAndPinchZoomsAroundTheFingers() {
        gesture.mode(PcInputMode.Touch)
        viewport.transform(50f, 50f, 50f, 50f, 2f)
        gesture.down(40f, 50f)
        gesture.move(42f, 50f, 0f, 16)
        assertOrigin(-50f, 0f)
        gesture.move(65f, 50f, 0f, 32)
        gesture.lift(65f, 50f, 48)
        assertOrigin(-25f, 0f)
        assertTrue(flings.single().first > 0f)
        gesture.coast(10f, 0f)
        assertOrigin(-15f, 0f)
        gesture.down(50f, 50f)
        gesture.addFinger(2, 50f, 50f, 30f, 60)
        gesture.move(50f, 50f, 60f, 76)
        gesture.lift(50f, 50f, 92)
        assertEquals(4f, viewport.zoom, 0f)
        assertTrue(pointers.isEmpty())
        assertTrue(scrolls.isEmpty())
    }

    @Test
    fun trackpadScrollIsFractionalAndFlingsOnBothAxes() {
        gesture.down(50f, 58f)
        gesture.addFinger(2, 50f, 58f, 30f, 10)
        gesture.move(46f, 50f, 30f, 26)
        gesture.move(42f, 48f, 30f, 42)
        gesture.lift(42f, 48f, 50)
        assertEquals(listOf(0.5f to 1f, 0.5f to 0.25f), scrolls.map { it.dx to it.dy })
        assertEquals(listOf(-250f to -125f), flings)
        assertEquals(1f, viewport.zoom, 0f)
        assertTrue(pointers.isEmpty())
    }

    @Test
    fun touchTwoFingerDragScrollsWhereTheFingersStarted() {
        gesture.mode(PcInputMode.Touch)
        gesture.down(40f, 50f)
        gesture.addFinger(2, 40f, 50f, 30f, 10)
        gesture.move(40f, 66f, 30f, 26)
        gesture.lift(40f, 66f, 30)
        val scroll = scrolls.single()
        assertEquals(0.4f, scroll.x, 0f)
        assertEquals(0.5f, scroll.y, 0f)
        assertEquals(0f, scroll.dx, 0f)
        assertEquals(-2f, scroll.dy, 0f)
        assertEquals(1f, viewport.zoom, 0f)
        assertOrigin(0f, 25f)
        assertTrue(pointers.isEmpty())
    }

    @Test
    fun touchHeldDragReleaseClampsAtTheEdgeAndCancelReleasesOnlyOnce() {
        gesture.mode(PcInputMode.Touch)
        gesture.down(20f, 50f)
        gesture.longPress()
        gesture.move(50f, 50f, 0f, 516)
        gesture.lift(120f, 86f, 532)
        assertEquals(PcPointer("up", "left", 1f, 1f), pointers.last())
        gesture.down(20f, 50f)
        gesture.longPress()
        gesture.move(50f, 50f, 0f, 548)
        gesture.cancel()
        gesture.cancel()
        assertEquals(listOf("down left", "move left", "move left", "up left", "down left", "move left", "cancel left"), actions())
    }

    @Test
    fun trackpadMovesByDeltaAndClicksAtTheCursor() {
        gesture.down(20f, 20f)
        gesture.move(30f, 25f, 0f, 16)
        gesture.lift(30f, 25f, 24)
        assertEquals(PcPointer("move", "left", 0.6f, 0.6f), pointers.single())
        for (time in listOf(30L, 100L)) {
            gesture.down(20f, 20f)
            gesture.lift(20f, 20f, time)
        }
        tapWith(2)
        tapWith(3)
        assertEquals(listOf("move left", "down left", "up left", "down left", "up left",
            "down right", "up right", "down middle", "up middle"), actions())
        assertTrue(pointers.all { it.x == 0.6f && it.y == 0.6f })
    }

    @Test
    fun touchTwoFingerTapRightClicksAtItsCenter() {
        gesture.mode(PcInputMode.Touch)
        tapWith(2, 40f)
        assertEquals(listOf(PcPointer("down", "right", 0.4f, 0.5f), PcPointer("up", "right", 0.4f, 0.5f)), pointers)
    }

    @Test
    fun trackpadHoldDrawsIndicatorThenDragsUntilLift() {
        gesture.down(20f, 20f)
        gesture.longPress()
        assertTrue(gesture.held)
        assertEquals(PcPointer("down", "left", 0.5f, 0.5f), pointers.single())
        gesture.move(30f, 20f, 0f, 520)
        gesture.lift(35f, 20f, 536)
        assertEquals(0.65f, pointers.last().x, 0.0001f)
        assertEquals(0.5f, pointers.last().y, 0f)
        assertEquals(listOf("down left", "move left", "move left", "up left"), actions())
        assertFalse(gesture.held)
    }

    @Test
    fun trackpadPinchZoomsAroundTheCursorAndTheViewFollowsItAcrossThePicture() {
        gesture.down(40f, 50f)
        gesture.addFinger(2, 40f, 50f, 20f, 10)
        gesture.move(40f, 50f, 60f, 26)
        assertEquals(3f, viewport.zoom, 0f)
        assertEquals(50f, viewport.left + viewport.pictureWidth * gesture.cursorX, 0.001f)
        gesture.move(40f, 50f, 200f, 42)
        assertEquals(5f, viewport.zoom, 0f)
        gesture.lift(40f, 50f, 50)
        gesture.down(20f, 50f)
        gesture.move(120f, 50f, 0f, 66)
        assertEquals(0.7f, gesture.cursorX, 0.0001f)
        assertEquals(50f, viewport.left + viewport.pictureWidth * gesture.cursorX, 0.001f)
        gesture.move(500f, 50f, 0f, 82)
        assertEquals(1f, gesture.cursorX, 0f)
        assertEquals(100f, viewport.left + viewport.pictureWidth * gesture.cursorX, 0f)
        viewport.resize(200, 100, 200, 100)
        gesture.follow()
        assertEquals(5f, viewport.zoom, 0f)
        assertEquals(200f, viewport.left + viewport.pictureWidth * gesture.cursorX, 0f)
        viewport.fit()
        assertOrigin(0f, 0f)
        assertEquals(1f, viewport.zoom, 0f)
        assertTrue(scrolls.isEmpty())
    }

    @Test
    fun threeFingerVerticalSwipesAndEdgeExclusion() {
        threeFingerSwipe(50f, 15f)
        threeFingerSwipe(50f, 85f)
        threeFingerSwipe(2f, 15f)
        gesture.down(98f, 50f)
        gesture.move(60f, 50f, 0f, 16)
        gesture.longPress()
        gesture.lift(60f, 50f, 50)
        assertEquals(listOf(true, false), keyboard)
        assertTrue(pointers.isEmpty())
    }

    @Test
    fun touchTapAtTheScreenEdgeClicksButAnEdgeSwipeIsIgnored() {
        gesture.mode(PcInputMode.Touch)
        gesture.down(98f, 50f)
        gesture.lift(98f, 50f, 20)
        assertEquals(listOf("down left", "up left"), actions())
        pointers.clear()
        gesture.down(98f, 50f)
        gesture.move(60f, 50f, 0f, 16)
        gesture.lift(60f, 50f, 30)
        assertTrue(pointers.isEmpty())
    }

    @Test
    fun trackpadPinchKeepsTheCursorInPlaceWhereverTheFingersAre() {
        gesture.down(10f, 50f)
        gesture.addFinger(2, 10f, 50f, 20f, 10)
        gesture.move(10f, 50f, 100f, 26)
        assertEquals(5f, viewport.zoom, 0f)
        assertEquals(50f, viewport.left + viewport.pictureWidth * gesture.cursorX, 0.001f)
        assertEquals(50f, viewport.top + viewport.pictureHeight * gesture.cursorY, 0.001f)
    }

    @Test
    fun aTwoFingerGestureStaysWhatItStartedAs() {
        gesture.down(40f, 50f)
        gesture.addFinger(2, 40f, 50f, 20f, 10)
        gesture.move(46f, 50f, 24f, 26)
        gesture.move(46f, 50f, 60f, 42)
        assertEquals(1f, viewport.zoom, 0f)
        assertEquals(1, scrolls.size)
    }

    @Test
    fun trackpadFlickKeepsTheCursorMovingAndTheCursorStaysOnADisplay() {
        viewport.show(listOf(PcRegion(0f, 0f, 0.4f, 1f), PcRegion(0.6f, 0f, 1f, 0.5f)))
        gesture.place(0.5f, 0.9f)
        assertEquals(0.4f, gesture.cursorX, 0f)
        assertEquals(0.9f, gesture.cursorY, 0f)
        assertEquals(PcPointer("move", "left", 0.4f, 0.9f), pointers.single())
        gesture.down(20f, 50f)
        gesture.move(30f, 50f, 0f, 16)
        gesture.lift(30f, 50f, 24)
        assertEquals(0.4f, gesture.cursorX, 0f)
        assertEquals(1, flings.size)
        gesture.coast(40f, -25f)
        assertEquals(0.8f, gesture.cursorX, 0.0001f)
        assertEquals(0.4f, gesture.cursorY, 0.0001f)
        assertEquals(PcPointer("move", "left", gesture.cursorX, gesture.cursorY), pointers.last())
    }

    @Test
    fun eachDisplayCanBeZoomedFiveTimesPastItsOwnFit() {
        val wide = PcScreenViewport().apply { resize(100, 100, 400, 100) }
        wide.show(listOf(PcRegion(0f, 0f, 0.5f, 1f), PcRegion(0.5f, 0f, 1f, 1f)))
        assertEquals(2f, wide.fitZoom(wide.regions[0]), 0f)
        assertEquals(10f, wide.maxZoom, 0f)
        wide.frame(2f, 0.25f, 0.5f)
        assertEquals(0f, wide.left, 0f)
        assertEquals(100f, wide.pictureWidth * wide.regions[0].width, 0f)
        assertEquals(wide.regions[1], wide.regionAt(0.75f, 0.5f))
    }

    @Test
    fun aTwoFingerScrollWorksWhenTheFirstFingerLandedAtTheEdgeAndASmallSpreadDoesNotZoom() {
        gesture.down(4f, 50f)
        gesture.addFinger(2, 30f, 50f, 50f, 10)
        gesture.move(30f, 42f, 50f, 26)
        assertEquals(1, scrolls.size)
        gesture.lift(30f, 42f, 200)
        gesture.down(40f, 50f)
        gesture.addFinger(2, 40f, 50f, 20f, 210)
        gesture.move(40f, 50f, 28f, 226)
        gesture.move(40f, 59f, 28f, 242)
        assertEquals(1f, viewport.zoom, 0f)
        assertEquals(2, scrolls.size)
    }

    @Test
    fun fingersLandingWithDriftStillTap() {
        gesture.down(50f, 50f)
        gesture.move(60f, 50f, 0f, 16)
        gesture.addFinger(2, 60f, 50f, 20f, 20)
        gesture.lift(60f, 50f, 30)
        assertEquals(listOf("down right", "up right"), actions().drop(1))
    }

    @Test
    fun aSecondFingerEndsADragWithoutClicking() {
        gesture.down(20f, 20f)
        gesture.longPress()
        gesture.addFinger(2, 20f, 20f, 20f, 10)
        gesture.lift(20f, 20f, 30)
        assertEquals(listOf("down left", "cancel left"), actions())
    }

    @Test
    fun trackpadFlushesTheLastThrottledMoveOnLift() {
        gesture.down(20f, 20f)
        gesture.move(40f, 20f, 0f, 16)
        gesture.move(55f, 20f, 0f, 24)
        gesture.lift(55f, 20f, 28)
        assertEquals("move left", actions().last())
        assertEquals(0.85f, pointers.last().x, 0.0001f)
    }

    @Test
    fun aHeldDragMovesWithinTheSlop() {
        gesture.down(20f, 20f)
        gesture.longPress()
        gesture.move(24f, 20f, 0f, 520)
        gesture.lift(24f, 20f, 536)
        assertEquals(0.54f, gesture.cursorX, 0.0001f)
        assertEquals("up left", actions().last())
    }

    private fun threeFingerSwipe(x: Float, toY: Float) {
        gesture.down(x, 50f)
        gesture.addFinger(2, x, 50f, 20f, 10)
        gesture.addFinger(3, x, 50f, 0f, 20)
        gesture.move(x, toY, 0f, 40)
        gesture.lift(x, toY, 50)
    }

    private fun tapWith(count: Int, x: Float = 50f) {
        gesture.down(x, 50f)
        gesture.addFinger(2, x, 50f, 20f, 10)
        if (count == 3) gesture.addFinger(3, x, 50f, 0f, 20)
        gesture.lift(x, 50f, 30)
        gesture.lift(x, 50f, 40)
    }

    private fun assertOrigin(x: Float, y: Float) {
        assertEquals(x, viewport.left, 0f)
        assertEquals(y, viewport.top, 0f)
    }

    private fun actions() = pointers.map { "${it.action} ${it.button}" }
}
