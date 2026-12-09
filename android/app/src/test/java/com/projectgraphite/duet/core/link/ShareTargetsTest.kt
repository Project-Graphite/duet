package com.projectgraphite.duet.core.link

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class ShareTargetsTest {
    @Test
    fun aShortcutIdRoundTripsToItsPc() {
        assertEquals("7f3c", ShareTargets.pcId(ShareTargets.shortcutId("7f3c")))
    }

    @Test
    fun otherShortcutsAreNotShareTargets() {
        assertNull(ShareTargets.pcId("audio"))
        assertNull(ShareTargets.pcId(null))
    }
}
