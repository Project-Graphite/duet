package com.projectgraphite.duet.feature.screen

import android.content.ClipData
import com.projectgraphite.duet.core.Control
import com.projectgraphite.duet.core.Copied
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.emptyFlow
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ScreenControlTest {
    private class FakeControl(private val starts: Boolean, running: Boolean = false) : Control {
        override val active = MutableStateFlow(running)
        override val unavailable = MutableStateFlow<String?>(null)
        override val copied = emptyFlow<Copied>()
        val received = mutableListOf<String>()
        var begun = 0
        var ended = 0

        override suspend fun begin(): Boolean {
            begun++
            if (starts) active.value = true
            return active.value
        }

        override fun end() {
            ended++
        }

        override fun readClipboard(manual: Boolean, result: (ClipData?) -> Unit) = result(null)

        override fun pointer(action: String, x: Float, y: Float) {
            received += "pointer"
        }

        override fun scroll(x: Float, y: Float, dx: Float, dy: Float) {
            received += "scroll"
        }

        override fun key(key: String) {
            received += "key"
        }

        override fun text(value: String) {
            received += "text"
        }
    }

    private val lines = listOf(
        """{"t":"pointer","action":"down","x":0.5,"y":0.5}""",
        """{"t":"scroll","x":0.5,"y":0.5,"dy":1}""",
        """{"t":"key","key":"back"}""",
        """{"t":"text","value":"a"}""",
    ).map { parseMessage(it)!! }

    private fun ScreenControl.send() = lines.forEach { (type, body) -> handle(type, body) }

    @Test
    fun aStreamThatDidNotAskForControlIgnoresControlLinesEvenWithTheServiceOn() = runBlocking {
        val control = FakeControl(starts = true, running = true)
        val screen = ScreenControl(control, asked = false)
        assertFalse(screen.begin())
        screen.send()
        assertEquals(emptyList<String>(), control.received)
        assertFalse(screen.end())
        assertEquals(0, control.begun)
        assertEquals(0, control.ended)
    }

    @Test
    fun aGrantedStreamForwardsControlLinesAndEndsControl() = runBlocking {
        val control = FakeControl(starts = true)
        val screen = ScreenControl(control, asked = true)
        assertTrue(screen.begin())
        screen.send()
        assertEquals(listOf("pointer", "scroll", "key", "text"), control.received)
        assertTrue(screen.end())
        assertEquals(1, control.ended)
    }

    @Test
    fun controlThatStartsTooLateIsEndedAndActsIfTheServiceComesUpLater() = runBlocking {
        val control = FakeControl(starts = false)
        val screen = ScreenControl(control, asked = true)
        assertFalse(screen.begin())
        assertEquals(1, control.ended)
        control.active.value = true
        screen.send()
        assertEquals(listOf("pointer", "scroll", "key", "text"), control.received)
        assertTrue(screen.end())
        assertEquals(2, control.ended)
    }

    @Test
    fun aStreamThatAskedActsOnceThePersonTurnsTheServiceOnByHand() = runBlocking {
        val control = FakeControl(starts = false)
        val screen = ScreenControl(control, asked = true)
        assertFalse(screen.begin())
        screen.send()
        assertEquals(emptyList<String>(), control.received)
        control.active.value = true
        screen.send()
        assertEquals(listOf("pointer", "scroll", "key", "text"), control.received)
        control.active.value = false
        screen.send()
        assertEquals(4, control.received.size)
    }

    @Test
    fun controlIsEndedWhenTheStreamEndsBeforeItStarted() {
        val control = object : Control by FakeControl(starts = false) {
            var ended = 0

            override suspend fun begin(): Boolean = throw CancellationException("stream ended")

            override fun end() {
                ended++
            }
        }
        val screen = ScreenControl(control, asked = true)
        runCatching { runBlocking { screen.begin() } }
        assertTrue(screen.end())
        assertEquals(1, control.ended)
    }

    @Test
    fun controlPreparedForADeclinedScreenIsEnded() {
        val control = FakeControl(starts = true)
        val screen = ScreenControl(control, asked = true)
        screen.prepare()
        assertTrue(screen.end())
        assertEquals(1, control.ended)
        assertEquals(0, control.begun)
    }

    @Test
    fun withoutAControlFeatureNothingIsLent() = runBlocking {
        val screen = ScreenControl(null, asked = true)
        assertFalse(screen.begin())
        screen.send()
        assertFalse(screen.end())
    }
}
