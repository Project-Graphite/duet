package com.projectgraphite.duet.feature.control

import com.projectgraphite.duet.feature.clipboard.ClipboardMode
import org.junit.Assert.assertEquals
import org.junit.Test

class ControlPolicyTest {
    @Test
    fun bankingSafeRequiresBothAControlSessionAndTheGrantAndNeverWatchesCopies() {
        for (mode in ClipboardMode.entries) {
            for (manual in listOf(false, true)) {
                assertEquals(ControlPolicy(false, false), controlPolicy(true, false, mode, false, manual))
                assertEquals(ControlPolicy(false, false), controlPolicy(true, false, mode, true, manual))
                assertEquals(ControlPolicy(false, false), controlPolicy(true, true, mode, false, manual))
                assertEquals(ControlPolicy(true, false), controlPolicy(true, true, mode, true, manual))
            }
        }
    }

    @Test
    fun legacyModeUsesTheGrantForControlOrCopyDemandAndKeepsManualEnablement() {
        for (mode in ClipboardMode.entries) {
            assertEquals(ControlPolicy(false, false), controlPolicy(false, true, mode, false, false))
            assertEquals(ControlPolicy(mode.toPc, mode.toPc), controlPolicy(false, false, mode, true, false))
            assertEquals(ControlPolicy(true, mode.toPc), controlPolicy(false, true, mode, true, false))
            assertEquals(ControlPolicy(true, mode.toPc), controlPolicy(false, false, mode, false, true))
        }
    }
}
