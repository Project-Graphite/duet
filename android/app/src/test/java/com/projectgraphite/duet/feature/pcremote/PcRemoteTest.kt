package com.projectgraphite.duet.feature.pcremote

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PcRemoteTest {
    private fun result(line: String) = parseMessage(line)!!.second.decode<OpenUrlResult>()

    @Test
    fun theFirstWebLinkInSharedTextIsTaken() {
        assertEquals("https://example.com/page?x=1#top", firstLink("Look at this https://example.com/page?x=1#top and http://other.org"))
        assertEquals("http://example.com", firstLink("http://example.com"))
        assertEquals("HTTPS://EXAMPLE.COM/A", firstLink("see HTTPS://EXAMPLE.COM/A"))
    }

    @Test
    fun punctuationAfterALinkIsLeftOut() {
        assertEquals("https://example.com/a", firstLink("(https://example.com/a)"))
        assertEquals("https://en.wikipedia.org/wiki/Foo_(bar)", firstLink("https://en.wikipedia.org/wiki/Foo_(bar)"))
        assertEquals("https://en.wikipedia.org/wiki/Foo_(bar)", firstLink("(see https://en.wikipedia.org/wiki/Foo_(bar))."))
        assertEquals("https://x.com/a", firstLink("(see https://x.com/a)."))
        assertEquals("https://x.com/it's-here", firstLink("read https://x.com/it's-here now"))
        assertEquals("https://example.com/a", firstLink("Read https://example.com/a, then reply!"))
    }

    @Test
    fun textWithoutAWebLinkGivesNothing() {
        assertNull(firstLink(null))
        assertNull(firstLink(""))
        assertNull(firstLink("no link here"))
        assertNull(firstLink("ftp://example.com/file mailto:a@example.com javascript:alert(1)"))
        assertNull(firstLink("https:// https:///path"))
        assertEquals("https://example.com", firstLink("ftp://x.test https://example.com"))
    }

    @Test
    fun messagesAreEncodedAsOnTheWire() {
        assertEquals("""{"key":"playPause","t":"pcMediaKey"}""", DuetJson.encodeToString(PcMediaKey("playPause")))
        assertEquals("""{"request":4,"url":"https://example.com/page","t":"openUrl"}""", DuetJson.encodeToString(OpenUrl(4, "https://example.com/page")))
    }

    @Test
    fun whatThePcPlaysIsRead() {
        val playing = { line: String -> parseMessage(line)!!.second.decode<PcPlaying>() }
        assertEquals(PcPlaying("Night drive", "The Commuters", true, "AQID"), playing("""{"t":"pcPlaying","title":"Night drive","artist":"The Commuters","playing":true,"art":"AQID"}"""))
        assertEquals(PcPlaying("Clip", null, false, null), playing("""{"t":"pcPlaying","title":"Clip","artist":null,"playing":false,"art":null}"""))
        assertEquals(PcPlaying(), playing("""{"t":"pcPlaying"}"""))
    }

    @Test
    fun resultsAreReadAndWorded() {
        val ok = result("""{"t":"openUrlResult","request":4,"ok":true}""")
        assertEquals(4L, ok.request)
        assertEquals(UiText(R.string.pcremote_opened_on, listOf("Desk")), ok.message("Desk"))
        val failure = { error: String -> result("""{"t":"openUrlResult","request":5,"ok":false,"error":"$error"}""").message("Desk") }
        assertEquals(UiText(R.string.pcremote_locked), failure("locked"))
        assertEquals(UiText(R.string.pcremote_busy), failure("busy"))
        assertEquals(UiText(R.string.pcremote_invalid), failure("invalid"))
        assertEquals(UiText(R.string.pcremote_failed), failure("failed"))
    }

    @Test
    fun aReplyFinishesItsRequestOnce() {
        val pending = PendingLinks()
        val first = pending.begin()
        val second = pending.begin()
        assertEquals(1L, first)
        assertEquals(2L, second)
        assertTrue(pending.finish(first))
        assertFalse(pending.finish(first))
        assertTrue(pending.finish(second))
    }

    @Test
    fun aReplyToAnUnknownRequestIsIgnored() {
        val pending = PendingLinks()
        pending.begin()
        assertFalse(pending.finish(99))
        assertTrue(pending.finish(1))
    }

    @Test
    fun aTimedOutRequestIgnoresALateReply() {
        val pending = PendingLinks()
        val request = pending.begin()
        assertTrue(pending.finish(request))
        assertFalse(pending.finish(request))
    }

    @Test
    fun disconnectingForgetsEveryRequest() {
        val pending = PendingLinks()
        val request = pending.begin()
        pending.clear()
        assertFalse(pending.finish(request))
        assertEquals(2L, pending.begin())
    }

    @Test
    fun aWholeSharedLinkIsSentAsItIs() {
        assertEquals("https://example.com/search?q=why?", firstLink("https://example.com/search?q=why?"))
        assertEquals("https://example.com/a.", firstLink("  https://example.com/a.\n"))
        assertEquals("https://example.com/a)", firstLink("https://example.com/a)"))
        assertEquals("https://example.com/search?q=why", firstLink("Try https://example.com/search?q=why?"))
        assertEquals("https://example.com/a", firstLink("https://example.com/a. Then https://example.com/b"))
    }

    @Test
    fun disconnectingTellsWhetherARequestWasOutstanding() {
        val pending = PendingLinks()
        assertFalse(pending.clear())
        pending.begin()
        assertTrue(pending.clear())
        assertFalse(pending.clear())
    }

    @Test
    fun onlyAPcOnTwoPointSevenOrNewerUnderstandsTheRemote() {
        assertFalse(pcUnderstandsRemote("2.6.9"))
        assertFalse(pcUnderstandsRemote("2.6.0"))
        assertFalse(pcUnderstandsRemote("1.9.9"))
        assertTrue(pcUnderstandsRemote("2.7.0"))
        assertTrue(pcUnderstandsRemote("2.7.3"))
        assertTrue(pcUnderstandsRemote("2.10.0"))
        assertTrue(pcUnderstandsRemote("3.0.0"))
    }

    @Test
    fun aDevelopmentOrUnreadableVersionCountsAsNewEnough() {
        assertTrue(pcUnderstandsRemote("0.0.0"))
        assertTrue(pcUnderstandsRemote(""))
        assertTrue(pcUnderstandsRemote(null))
        assertTrue(pcUnderstandsRemote("dev"))
        assertTrue(pcUnderstandsRemote("2.7"))
        assertTrue(pcUnderstandsRemote("2.7.0-beta"))
    }
}
