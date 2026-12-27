package com.projectgraphite.duet.feature.mods

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ModNoticesTest {
    private val up = Raised(1, up = true, asks = true)

    @Test
    fun aNoticeIsRaisedOnceAndThenOnlyChanged() {
        assertEquals(NoticeStep.Raise, noticeStep(null, there = false, look = 1, wanted = true))
        assertEquals(NoticeStep.Leave, noticeStep(up, there = true, look = 1, wanted = true))
        assertEquals(NoticeStep.Change, noticeStep(up, there = true, look = 2, wanted = true))
        assertEquals(NoticeStep.Leave, noticeStep(up, there = false, look = 2, wanted = true))
    }

    @Test
    fun aNoticeAboutWhatIsOpenIsTakenBackAndComesAgainQuietly() {
        assertEquals(NoticeStep.TakeBack, noticeStep(up, there = true, look = 1, wanted = false))
        assertEquals(NoticeStep.Leave, noticeStep(null, there = false, look = 1, wanted = false))
        assertEquals(NoticeStep.RaiseQuietly, noticeStep(up.copy(up = false), there = false, look = 1, wanted = true))
        assertEquals(NoticeStep.Leave, noticeStep(up, there = false, look = 1, wanted = false))
    }

    @Test
    fun aNoticeAsksWhenAButtonAnswersIt() {
        assertTrue(ModNotice(said("""{"mod":"agents","id":"request/31","buttons":[{"title":"Allow","press":{"allow":31}}]}""")).asks)
        val ended = ModNotice(said("""{"mod":"agents","id":"ended/1","until":9,"quiet":true,"about":"session/1","buttons":[{"title":"Reply","press":{"say":1},"write":{"hint":"Message"}}]}"""))
        assertFalse(ended.asks)
        assertEquals("agents/ended/1", ended.name)
        assertEquals(9L, ended.until)
        assertTrue(ended.quiet)
    }
}
