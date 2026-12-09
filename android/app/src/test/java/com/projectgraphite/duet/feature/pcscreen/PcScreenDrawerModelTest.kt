package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PcScreenDrawerModelTest {
    private val landscapeMonitor = PcMonitor("a", "Monitor 1", 2560, 1440, true)
    private val portraitMonitor = PcMonitor("b", "Monitor 2", 1080, 1920, false)

    @Test
    fun displayRowShowsOnlyWithMoreThanOneMonitor() {
        assertFalse(pcDrawerRows(1, false, false, PcInputMode.Trackpad).display)
        assertTrue(pcDrawerRows(2, false, false, PcInputMode.Trackpad).display)
        assertTrue(pcDrawerRows(3, false, false, PcInputMode.Touch).display)
    }

    @Test
    fun ctrlAltDelAndAwayLineAndKeyboardShortcutFollowTheirConditions() {
        val plain = pcDrawerRows(1, false, false, PcInputMode.Touch)
        assertFalse(plain.ctrlAltDel)
        assertFalse(plain.awayLine)
        assertFalse(plain.keyboardShortcut)
        val full = pcDrawerRows(1, true, true, PcInputMode.Trackpad)
        assertTrue(full.ctrlAltDel)
        assertTrue(full.awayLine)
        assertTrue(full.keyboardShortcut)
    }

    @Test
    fun monitorsAreTaggedPortraitOnlyWhenTallerThanWide() {
        assertEquals(UiText(R.string.pcscreen_verbatim, listOf("Monitor 1")), pcMonitorValue(landscapeMonitor))
        assertEquals(UiText(R.string.pcscreen_monitor_portrait, listOf("Monitor 2")), pcMonitorValue(portraitMonitor))
        assertEquals("1080 × 1920", pcMonitorResolution(portraitMonitor))
        assertFalse(pcMonitorPortrait(PcMonitor("c", "Square", 1000, 1000, false)))
    }

    @Test
    fun displayRowNamesWhatIsShown() {
        val monitors = listOf(landscapeMonitor, portraitMonitor, PcMonitor("c", "Monitor 3", 1920, 464, false))
        assertEquals(UiText(R.string.pcscreen_monitor_portrait, listOf("Monitor 2")), pcDisplaysValue(monitors, listOf("b")))
        assertEquals(UiText(R.string.pcscreen_all_displays), pcDisplaysValue(monitors, listOf("a", "b", "c")))
        assertEquals(UiText(R.string.pcscreen_displays_of, listOf(2, 3)), pcDisplaysValue(monitors, listOf("a", "c")))
        assertNull(pcDisplaysValue(monitors, emptyList()))
    }

    @Test
    fun backClosesTheKeyboardThenTheDrawerThenOpensTheDrawerAndOnlyFinishesBeforeASession() {
        assertEquals(PcBackAction.HideKeyboard, pcBackAction(true, true, true))
        assertEquals(PcBackAction.CloseDrawer, pcBackAction(false, true, true))
        assertEquals(PcBackAction.OpenDrawer, pcBackAction(false, false, true))
        assertEquals(PcBackAction.Finish, pcBackAction(false, false, false))
    }

    @Test
    fun routeLabelNamesAwayOrWiFi() {
        assertEquals(R.string.route_away, pcRouteLabel(true))
        assertEquals(R.string.route_wifi, pcRouteLabel(false))
    }

    private fun card(requested: Boolean = false, reconnecting: Boolean = false, enabled: Boolean? = true, monitors: Boolean = true, line: UiText? = null) =
        pcPreSessionCard("Desk", requested, reconnecting, enabled, monitors, line)

    @Test
    fun preSessionCardNamesTheStateAndOffersRetryOnlyWhenItCanHelp() {
        assertEquals(UiText(R.string.pcscreen_connecting_to, listOf("Desk")), card(requested = true)!!.title)
        assertTrue(card(requested = true)!!.busy)
        assertNull(card(requested = true, reconnecting = true))
        assertEquals(UiText(R.string.pcscreen_off_on, listOf("Desk")), card(enabled = false)!!.title)
        assertFalse(card(enabled = false)!!.canRetry)
        assertEquals(UiText(R.string.pcscreen_is_locked, listOf("Desk")), card(line = pcScreenReason("locked"))!!.title)
        assertEquals(pcScreenReason("stopped-on-pc"), card(line = pcScreenReason("stopped-on-pc"))!!.title)
        assertFalse(card(line = pcScreenReason("timeout"), monitors = false)!!.canRetry)
        assertEquals(UiText(R.string.pcscreen_start), card()!!.retryLabel)
        assertNotNull(card(enabled = null, monitors = false))
    }

    @Test
    fun stripHasFourGroupsInOrderAndModifiersAreTheFirstGroupsLastFour() {
        assertEquals(listOf("Esc", "Tab", "Ctrl", "Alt", "Shift", "Win"), PC_STRIP_GROUPS[0].map { it.label })
        assertEquals(listOf("←", "↑", "↓", "→", "Home", "End", "PgUp", "PgDn"), PC_STRIP_GROUPS[1].map { it.label })
        assertEquals(listOf("Del", "Ins", "PrtSc"), PC_STRIP_GROUPS[2].map { it.label })
        assertEquals((1..12).map { "F$it" }, PC_STRIP_GROUPS[3].map { it.label })
        assertEquals(PC_MODIFIER_KEYS, PC_STRIP_GROUPS.flatten().map { it.name }.filter { it in PC_MODIFIER_KEYS }.toSet())
    }

    @Test
    fun winSendsItsKeyOnTheSecondTapWhileOtherModifiersLatch() {
        val modifiers = PcModifiers()
        assertTrue(modifiers.sendsKey("escape"))
        assertFalse(modifiers.sendsKey("win"))
        modifiers.tap("win")
        assertTrue(modifiers.sendsKey("win"))
        assertFalse(modifiers.sendsKey("ctrl"))
        modifiers.tap("ctrl")
        assertFalse(modifiers.sendsKey("ctrl"))
        modifiers.tap("ctrl")
        assertEquals(PcModifierState.Locked, modifiers.states["ctrl"])
    }
}
