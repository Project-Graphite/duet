package com.projectgraphite.duet.feature.control

data class Spot(val x: Float, val y: Float)

interface GestureSink {
    fun press(at: Spot, gesture: Int)

    fun drag(from: Spot, to: Spot, millis: Long, holding: Boolean, gesture: Int)

    fun swipe(from: Spot, to: Spot, millis: Long, gesture: Int)
}

class PointerGestures(private val sink: GestureSink, private val now: () -> Long) {
    private var held = false
    private var lifting = false
    private var last: Spot? = null
    private var lastAt = 0L
    private var next: Spot? = null
    private var inFlight: Int? = null
    private var count = 0

    fun down(at: Spot) {
        held = true
        lifting = false
        last = at
        lastAt = now()
        next = null
        dispatch { sink.press(at, it) }
    }

    fun move(to: Spot) = queue(to, false)

    fun up(at: Spot) = queue(at, true)

    fun release() {
        last?.let { queue(next ?: it, true) }
    }

    fun swipe(from: Spot, to: Spot, millis: Long) {
        held = false
        lifting = false
        next = null
        dispatch { sink.swipe(from, to, millis, it) }
    }

    fun completed(gesture: Int) {
        if (gesture != inFlight) return
        inFlight = null
        if (held) advance()
    }

    fun cancelled(gesture: Int) {
        if (gesture != inFlight) return
        inFlight = null
        held = false
        lifting = false
        next = null
    }

    private fun queue(to: Spot, lift: Boolean) {
        if (!held || lifting) return
        next = to
        lifting = lift
        if (inFlight == null) advance()
    }

    private fun advance() {
        val from = last ?: return
        val to = next ?: return
        val at = now()
        val millis = (at - lastAt).coerceIn(1, MAX_SEGMENT_MILLIS)
        val holding = !lifting
        last = to
        lastAt = at
        next = null
        if (!holding) {
            held = false
            lifting = false
        }
        dispatch { sink.drag(from, to, millis, holding, it) }
    }

    private fun dispatch(send: (gesture: Int) -> Unit) {
        val gesture = ++count
        inFlight = gesture
        send(gesture)
    }

    private companion object {
        const val MAX_SEGMENT_MILLIS = 50L
    }
}
