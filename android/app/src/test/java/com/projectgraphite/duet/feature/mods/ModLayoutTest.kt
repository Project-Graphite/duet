package com.projectgraphite.duet.feature.mods

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class ModLayoutTest {
    private val place = ModPlace("agents", with = said("""{"session":"a"}"""))

    private fun rows(text: String) = modView(said("""{"rows":[$text]}""")).rows

    private fun opened(with: String) = ModPlace("agents", with = said(with))

    private fun shape(blocks: List<ModBlock>) = blocks.joinToString(" ") { block ->
        when (block) {
            is ModBlock.Ask -> "ask${block.body.size}"
            is ModBlock.Line -> (if (block.first) "[" else "") + "line" + if (block.last) "]" else ""
            is ModBlock.One -> block.laid.row::class.simpleName!!
        }
    }

    @Test
    fun aRequestIsOneBlockAndLinesStandTogether() {
        val request = """{"id":"r","title":"Needs permission: Bash","tone":"accent","icon":"bell"},{"id":"r/what","text":"cargo test","as":"code"},{"id":"r/more","title":"Show all","here":"r/what","open":{"whole":1}},{"id":"r/decide","title":"Allow this?","buttons":[{"title":"Allow","press":1}]}"""
        assertEquals("HeadRow ask2 HeadRow [line line]", shape(blocks(laid(place, rows("""{"head":"Needs you"},$request,{"head":"Working"},{"title":"a","tone":"accent","open":1},{"title":"b"}""")))))
        assertEquals("[line] ask2 [line line]", shape(blocks(laid(place, rows("""{"title":"a"},$request,{"title":"b"},{"title":"c","buttons":[{"title":"Stop","press":2}]}""")))))
        assertEquals("[line] WordsRow [line]", shape(blocks(laid(place, rows("""{"title":"Kitchen"},{"text":"3 on","as":"quiet"},{"title":"Desk","buttons":[{"title":"Off","press":1}]}""")))))
    }

    @Test
    fun anUnfoldedLineShowsItsRowsBelowOrInThePlaceOfAnotherRow() {
        val rows = rows("""{"id":"t","text":"cut"},{"id":"m","title":"Show all","here":"t","open":{"whole":1}},{"id":"s","title":"3 steps","here":true,"open":{"steps":1}},{"id":"e","text":"end"}""")
        val whole = opened("""{"whole":1}""")
        val steps = opened("""{"steps":1}""")
        val contents = mapOf(whole to PlaceContent(modView(said("""{"rows":[{"id":"t","text":"all of it"}]}"""))), steps to PlaceContent(modView(said("""{"rows":[{"text":"one"},{"text":"one"}]}"""))))
        assertEquals(listOf("t", "m", "s", "e"), laid(place, rows, emptySet(), contents).map { it.key })
        val open = laid(place, rows, setOf(whole, steps), contents)
        assertEquals(listOf("all of it", null, null, "one", "one", "end"), open.map { (it.row as? WordsRow)?.text })
        assertEquals(open.size, open.map { it.key }.toSet().size)
        assertEquals(listOf(whole, place, place, steps, steps, place), open.map { it.place })
        assertEquals(listOf("t", "m", "s", "e"), laid(place, rows, setOf(whole), emptyMap()).map { it.key })
    }

    @Test
    fun namesThatComeTwiceStayApart() {
        val laid = laid(place, rows("""{"id":"a","text":"1"},{"id":"a","text":"2"},{"text":"3"},{"text":"3"}"""))
        assertEquals(4, laid.map { it.key }.toSet().size)
    }

    @Test
    fun aFilterHidesOtherRowsAndHeadsWithoutRows() {
        val rows = rows("""{"head":"Up"},{"title":"a","of":{"floor":"1"}},{"head":"Down"},{"title":"b","of":{"floor":"0"}},{"title":"c"}""")
        assertEquals(5, fitting(rows, emptyMap()).size)
        assertEquals(listOf("Down", "b", "c"), fitting(rows, mapOf("floor" to "0")).map { (it as? HeadRow)?.head ?: (it as LineRow).title })
    }

    @Test
    fun theLastPlaceToWriteStandsAtTheEndWithItsNotes() {
        val write = """{"id":"w","write":{"hint":"Message","press":1}}"""
        assertEquals(listOf("Reads it later"), written(laid(place, rows("""{"text":"a"},$write,{"text":"Reads it later","as":"quiet"}""")))!!.notes)
        assertNull(written(laid(place, rows("""$write,{"title":"a"}"""))))
        assertNull(written(laid(place, rows("""{"text":"a"}"""))))
    }

    @Test
    fun timesCountOn() {
        assertEquals(listOf(0L, 0L, 1L, 2L, 3L), listOf(5L, -9L, 60L, 7_300L, 260_000L).map { ago(1_000_000_000L - it * 1000, 1_000_000_000L).args.firstOrNull() ?: 0L })
    }
}
