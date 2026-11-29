package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenGesturesTest {
    private val viewport = PcScreenViewport(100, 100, 200, 100)
    private val pointers = mutableListOf<PcPointer>()
    private val scrolls = mutableListOf<PcScroll>()
    private val gesture = PcScreenGestures(viewport, 5f, 8f, { pointers += it }, { scrolls += it }) {}

    @Test
    fun rejectsLetterboxingAndInvertsZoomAndPan() {
        assertNull(viewport.locate(PcPoint(50f, 24f)))
        assertEquals(PcPoint(1f, 1f), viewport.locate(PcPoint(100f, 75f)))
        val center = PcPoint(50f, 50f)
        viewport.transform(center, center, 2f)
        assertEquals(PcPoint(-50f, 0f), viewport.origin)
        assertEquals(PcPoint(0.25f, 0f), viewport.locate(PcPoint(0f, 0f)))
        viewport.transform(center, PcPoint(250f, -150f))
        assertEquals(PcPoint(0f, 0f), viewport.origin)
        assertEquals(PcPoint(0.25f, 0.5f), viewport.locate(center))
        assertEquals(PcPoint(1f, 0f), viewport.locate(PcPoint(300f, -100f), clamp = true))
    }

    @Test
    fun tapAndLongPressSendExactlyOneClickEach() {
        val center = PcPoint(50f, 50f)
        gesture.down(PcPoint(50f, 20f))
        gesture.up(center)
        gesture.down(center)
        gesture.up(center)
        gesture.down(center)
        gesture.longPress()
        gesture.up(center)
        assertEquals(listOf("down left", "up left", "down right", "up right"), actions())
        assertTrue(pointers.all { it.x == 0.5f && it.y == 0.5f })
    }

    @Test
    fun dragStartsAtTouchDownAndCancelsWhenPinchTakesOver() {
        gesture.down(PcPoint(25f, 50f))
        gesture.move(PcPoint(27f, 50f), 16)
        assertTrue(pointers.isEmpty())
        gesture.move(PcPoint(40f, 50f), 32)
        assertEquals(0.25f, pointers.first().x, 0f)
        gesture.beginMulti(PcPoint(50f, 50f), 30f)
        gesture.moveMulti(PcPoint(50f, 50f), 60f)
        gesture.up(PcPoint(80f, 50f))
        assertEquals(listOf("down left", "move left", "cancel left"), actions())
        assertEquals(2f, viewport.zoom, 0f)
    }

    @Test
    fun twoFingerTranslationScrollsAndPanMovesOnlyTheViewport() {
        gesture.beginMulti(PcPoint(50f, 58f), 30f)
        gesture.moveMulti(PcPoint(46f, 50f), 30f)
        gesture.moveMulti(PcPoint(42f, 50f), 30f)
        assertEquals(listOf(0 to 1, 1 to 0), scrolls.map { it.dx to it.dy })
        assertEquals(1f, viewport.zoom, 0f)
        gesture.cancel()
        viewport.transform(PcPoint(50f, 50f), PcPoint(50f, 50f), 2f)
        gesture.pan = true
        gesture.down(PcPoint(40f, 50f))
        gesture.move(PcPoint(65f, 50f), 48)
        gesture.up(PcPoint(65f, 50f))
        assertEquals(PcPoint(-25f, 0f), viewport.origin)
        assertTrue(pointers.isEmpty())
    }

    @Test
    fun dragReleaseClampsAtTheEdgeAndCancelReleasesOnlyOnce() {
        gesture.down(PcPoint(20f, 50f))
        gesture.move(PcPoint(50f, 50f), 16)
        gesture.up(PcPoint(120f, 86f))
        assertEquals(PcPointer("up", "left", 1f, 1f), pointers.last())
        gesture.down(PcPoint(20f, 50f))
        gesture.move(PcPoint(50f, 50f), 32)
        gesture.cancel()
        gesture.cancel()
        assertEquals(listOf("down left", "move left", "up left", "down left", "move left", "cancel left"), actions())
    }

    private fun actions() = pointers.map { "${it.action} ${it.button}" }
}
