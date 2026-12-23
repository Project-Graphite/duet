package com.projectgraphite.duet.feature.ring

import com.projectgraphite.duet.core.protocol.DuetJson
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class RingerTest {
    @Test
    fun anAlarmVolumeAndroidLeftAloneMeansThePhoneCannotRing() {
        assertFalse(alarmRaised(before = 3, after = 3, max = 7))
        assertFalse(alarmRaised(before = 0, after = 0, max = 7))
    }

    @Test
    fun aRaisedOrAlreadyFullAlarmVolumeRings() {
        assertTrue(alarmRaised(before = 3, after = 7, max = 7))
        assertTrue(alarmRaised(before = 7, after = 7, max = 7))
        assertTrue(alarmRaised(before = 3, after = 5, max = 7))
    }

    @Test
    fun aRingThatCouldNotStartSaysWhy() {
        assertEquals("""{"ringing":false,"error":"blocked","t":"ringState"}""", DuetJson.encodeToString(RingState(false, "blocked")))
    }
}
