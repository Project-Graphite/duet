package com.projectgraphite.duet.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class PopupsTest {
    @Test
    fun eachKindHasAQuietAndAPopUpChannel() {
        assertEquals("pairing.quiet", popupChannel(PopupKind.Pairing, false))
        assertEquals("pairing.popup", popupChannel(PopupKind.Pairing, true))
        val channels = PopupKind.entries.flatMap { listOf(popupChannel(it, false), popupChannel(it, true)) }
        assertEquals(channels.size, channels.toSet().size)
    }

    @Test
    fun newChannelsNeverReuseTheOldHighImportanceIds() {
        val old = setOf("pairing", "capture", "audio", "camera", "agents", "files", "photos", "ringing", "updates", "link")
        assertTrue(PopupKind.entries.flatMap { listOf(popupChannel(it, false), popupChannel(it, true)) }.none { it in old })
    }
}