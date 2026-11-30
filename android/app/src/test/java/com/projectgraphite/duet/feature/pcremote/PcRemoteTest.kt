package com.projectgraphite.duet.feature.pcremote

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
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
        assertEquals("https://example.com/a", firstLink("(https://example.com/a)."))
        assertEquals("https://example.com/a", firstLink("(https://example.com/a)"))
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
    fun resultsAreReadAndWorded() {
        val ok = result("""{"t":"openUrlResult","request":4,"ok":true}""")
        assertEquals(4L, ok.request)
        assertEquals("Opened on Desk", ok.message("Desk"))
        val failure = { error: String -> result("""{"t":"openUrlResult","request":5,"ok":false,"error":"$error"}""").message("Desk") }
        assertEquals("Your PC is locked.", failure("locked"))
        assertEquals("Try again in a moment.", failure("busy"))
        assertEquals("That link cannot be opened.", failure("invalid"))
        assertEquals("Your PC could not open the link.", failure("failed"))
    }
}
