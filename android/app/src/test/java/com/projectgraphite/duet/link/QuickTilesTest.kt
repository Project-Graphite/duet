package com.projectgraphite.duet.link

import android.service.quicksettings.Tile
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.LinkReason
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.LinkStatus
import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.UiText
import org.junit.Assert.assertEquals
import org.junit.Test

class QuickTilesTest {
    private val connected = LinkStatus(LinkState.Connected, RouteKind.WiFi)

    @Test
    fun anActionTileIsUnavailableUntilThePcIsConnected() {
        val face = tileFace(LinkStatus(LinkState.Waiting))
        assertEquals(Tile.STATE_UNAVAILABLE, face.state)
        assertEquals(UiText(R.string.link_waiting), face.subtitle)
    }

    @Test
    fun anActionTileIsInactiveWhenIdleAndActiveWhileItsActionRuns() {
        assertEquals(Tile.STATE_INACTIVE, tileFace(connected).state)
        assertEquals(UiText(R.string.tile_ready), tileFace(connected).subtitle)
        val active = tileFace(connected, UiText(R.string.tile_showing))
        assertEquals(Tile.STATE_ACTIVE, active.state)
        assertEquals(UiText(R.string.tile_showing), active.subtitle)
    }

    @Test
    fun theConnectionTileFollowsTheLink() {
        assertEquals(Tile.STATE_ACTIVE, connectionFace(connected, "Studio PC").state)
        assertEquals(UiText.verbatim("Studio PC"), connectionFace(connected, "Studio PC").subtitle)
        assertEquals(Tile.STATE_INACTIVE, connectionFace(LinkStatus(LinkState.Disconnected, reason = LinkReason.OnThisPhone), null).state)
        assertEquals(UiText(R.string.tile_tap_to_connect), connectionFace(LinkStatus(LinkState.Disconnected, reason = LinkReason.OnThisPhone), null).subtitle)
        assertEquals(Tile.STATE_INACTIVE, connectionFace(LinkStatus(LinkState.Reconnecting), null).state)
        assertEquals(Tile.STATE_UNAVAILABLE, connectionFace(LinkStatus(LinkState.NotPaired), null).state)
        assertEquals(UiText(R.string.link_not_paired), connectionFace(LinkStatus(LinkState.NotPaired), null).subtitle)
    }
}
