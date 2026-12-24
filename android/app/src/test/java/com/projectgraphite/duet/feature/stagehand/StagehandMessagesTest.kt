package com.projectgraphite.duet.feature.stagehand

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class StagehandMessagesTest {
    @Test
    fun messagesAreEncodedAsOnTheWire() {
        assertEquals("""{"t":"stagehandLook"}""", DuetJson.encodeToString(StagehandLook()))
        assertEquals("""{"request":2,"name":"everything","t":"stagehandPress"}""", DuetJson.encodeToString(StagehandPress(2, "everything")))
    }

    @Test
    fun aPcWithoutStagehandHasNothingSwitchedOn() {
        assertEquals(StagehandState(), parseMessage("""{"t":"stagehand","running":false}""")!!.second.decode<StagehandState>())
        assertEquals(StagehandState(running = true, lights = true, everythingOff = false), parseMessage("""{"t":"stagehand","running":true,"lights":true,"screens":false,"everythingOff":false}""")!!.second.decode<StagehandState>())
    }

    @Test
    fun thePcSaysWhetherStagehandIsOnThere() {
        fun on(line: String) = parseMessage(line)!!.second.decode<StagehandState>().on
        assertTrue(on("""{"t":"stagehand","on":true,"running":false}"""))
        assertFalse(on("""{"t":"stagehand","on":false,"running":false}"""))
        assertTrue(on("""{"t":"stagehand","running":true}"""))
        assertFalse(on("""{"t":"stagehand","running":false}"""))
    }

    @Test
    fun aFailedPressMayComeWithoutWords() {
        assertEquals(StagehandResult(3), parseMessage("""{"t":"stagehandResult","request":3,"ok":false,"text":null}""")!!.second.decode<StagehandResult>())
    }

    @Test
    fun onlyAPcThatKnowsStagehandIsAsked() {
        assertFalse(pcUnderstandsStagehand("2.22.1"))
        assertTrue(pcUnderstandsStagehand("2.23.0"))
    }
}
