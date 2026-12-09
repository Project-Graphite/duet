package com.projectgraphite.duet.widget

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.PairedPc
import com.projectgraphite.duet.core.QuickAction
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.UiText
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class WidgetStateTest {
    private val studio = PairedPc("7f3c", "Studio PC", "hash")
    private val laptop = PairedPc("a1b2", "Laptop", "hash")

    @Test
    fun theConnectedPcNamesTheWidget() {
        val shown = presence(LinkStatus(LinkState.Connected, RouteKind.WiFi), studio, listOf(studio, laptop), RouteKind.WiFi)
        assertEquals(UiText.verbatim("Studio PC"), shown.pcName)
        assertEquals(UiText(R.string.link_connected_route, listOf(UiText(R.string.route_wifi))), shown.label)
        assertTrue(shown.connected)
    }

    @Test
    fun aLonePairedPcNamesTheWidgetWhileOffline() {
        assertEquals(UiText.verbatim("Studio PC"), presence(LinkStatus(LinkState.Waiting), null, listOf(studio), null).pcName)
        assertEquals(UiText(R.string.widget_pc_name_generic), presence(LinkStatus(LinkState.Waiting), null, listOf(studio, laptop), null).pcName)
        val unpaired = presence(LinkStatus(LinkState.NotPaired), null, emptyList(), null)
        assertEquals(UiText(R.string.widget_pc_name_unpaired), unpaired.pcName)
        assertFalse(unpaired.connected)
    }

    @Test
    fun onlyOfferedQuickActionsBecomeWidgetButtonsInTheFixedOrder() {
        val offered = listOf("ring", "audio", "unknown", "clipboard").map { QuickAction(it, "Label $it") { error("unused") } }
        assertEquals(listOf("clipboard", "audio", "ring"), widgetActions(offered).map { it.id })
        assertEquals(emptyList<String>(), widgetActions(emptyList()).map { it.id })
    }
}
