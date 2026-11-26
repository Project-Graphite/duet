package com.projectgraphite.duet.feature.control

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class EnabledServicesTest {
    private val services = EnabledServices("com.projectgraphite.duet", "com.projectgraphite.duet.feature.control.ControlService")
    private val long = "com.projectgraphite.duet/com.projectgraphite.duet.feature.control.ControlService"
    private val short = "com.projectgraphite.duet/.feature.control.ControlService"
    private val other = "com.example.reader/com.example.reader.ScreenReader"

    @Test
    fun bothFormsAreRecognised() {
        assertTrue(services.lists(long))
        assertTrue(services.lists("$other:$short"))
        assertFalse(services.lists(other))
        assertFalse(services.lists(null))
        assertFalse(services.lists("com.projectgraphite.duet.other/.feature.control.ControlService"))
    }

    @Test
    fun removingKeepsOtherServicesByteForByte() {
        assertEquals("$other::x/y", services.without("$other:$short::x/y:$long"))
        assertEquals("", services.without(short))
        assertEquals("", services.without(null))
    }

    @Test
    fun addingNeverDuplicates() {
        assertEquals("$other:$long", services.with(other))
        assertEquals(long, services.with(""))
        assertEquals(long, services.with(null))
        assertEquals("$short:$other", services.with("$short:$other"))
    }
}
