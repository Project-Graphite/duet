package com.projectgraphite.duet.feature.control

import org.junit.Assert.assertEquals
import org.junit.Test

class PointerGesturesTest {
    private class Recorder : GestureSink {
        val sent = mutableListOf<String>()
        var last = 0

        override fun press(at: Spot, gesture: Int) {
            last = gesture
            sent += "press ${at.x}"
        }

        override fun drag(from: Spot, to: Spot, millis: Long, holding: Boolean, gesture: Int) {
            last = gesture
            sent += if (holding) "drag ${to.x}" else "lift ${to.x}"
        }

        override fun swipe(from: Spot, to: Spot, millis: Long, gesture: Int) {
            last = gesture
            sent += "swipe ${to.x}"
        }
    }

    private var clock = 0L
    private val sink = Recorder()
    private val gestures = PointerGestures(sink) { clock++ }

    private fun spot(x: Float) = Spot(x, 0f)

    private fun finish() = gestures.completed(sink.last)

    @Test
    fun aMoveOrUpAfterAScrollIsIgnored() {
        gestures.swipe(spot(1f), spot(2f), 200)
        finish()
        gestures.move(spot(3f))
        gestures.up(spot(4f))
        gestures.release()
        assertEquals(listOf("swipe 2.0"), sink.sent)
    }

    @Test
    fun aScrollDuringADragEndsTheDrag() {
        gestures.down(spot(1f))
        gestures.swipe(spot(1f), spot(2f), 200)
        gestures.completed(1)
        finish()
        gestures.move(spot(3f))
        assertEquals(listOf("press 1.0", "swipe 2.0"), sink.sent)
    }

    @Test
    fun aLateMoveAfterAQueuedUpDoesNotKeepTheFingerDown() {
        gestures.down(spot(1f))
        gestures.up(spot(2f))
        gestures.move(spot(3f))
        finish()
        finish()
        gestures.move(spot(4f))
        assertEquals(listOf("press 1.0", "lift 2.0"), sink.sent)
    }

    @Test
    fun cancelFromThePcLiftsWhereItIs() {
        gestures.down(spot(1f))
        finish()
        gestures.move(spot(2f))
        finish()
        gestures.up(spot(3f))
        finish()
        assertEquals(listOf("press 1.0", "drag 2.0", "lift 3.0"), sink.sent)
    }

    @Test
    fun androidCancellingMidDragDropsTheRestOfTheStroke() {
        gestures.down(spot(1f))
        finish()
        gestures.move(spot(2f))
        gestures.cancelled(sink.last)
        gestures.move(spot(3f))
        gestures.up(spot(4f))
        assertEquals(listOf("press 1.0", "drag 2.0"), sink.sent)
    }

    @Test
    fun aLateCallbackFromASupersededGestureDoesNotTouchTheCurrentOne() {
        gestures.down(spot(1f))
        val first = sink.last
        gestures.down(spot(5f))
        gestures.cancelled(first)
        finish()
        gestures.move(spot(6f))
        assertEquals(listOf("press 1.0", "press 5.0", "drag 6.0"), sink.sent)
    }

    @Test
    fun endingMidPressLiftsTheFingerOnce() {
        gestures.down(spot(1f))
        finish()
        gestures.release()
        finish()
        gestures.release()
        assertEquals(listOf("press 1.0", "lift 1.0"), sink.sent)
    }

    @Test
    fun endingWhileAMoveWaitsLiftsAtTheLatestPoint() {
        gestures.down(spot(1f))
        gestures.move(spot(2f))
        gestures.release()
        finish()
        assertEquals(listOf("press 1.0", "lift 2.0"), sink.sent)
    }

    @Test
    fun aFloodOfMovesKeepsOnlyTheLatestWhileAGestureIsInFlight() {
        gestures.down(spot(1f))
        (2..500).forEach { gestures.move(spot(it.toFloat())) }
        finish()
        finish()
        assertEquals(listOf("press 1.0", "drag 500.0"), sink.sent)
    }

    @Test
    fun movesWithoutADownAreIgnored() {
        gestures.move(spot(1f))
        gestures.up(spot(2f))
        assertEquals(emptyList<String>(), sink.sent)
    }
}
