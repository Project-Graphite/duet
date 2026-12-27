package com.projectgraphite.duet.feature.mods

import com.projectgraphite.duet.core.protocol.DuetJson
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Test

internal fun said(text: String) = DuetJson.parseToJsonElement(text).jsonObject

class ModViewTest {
    @Test
    fun everyKindOfRowIsReadAndUnknownOnesAreLeftOut() {
        val view = modView(
            said(
                """{"title":"All","note":"n","now":true,"about":"x/1","earlier":{"before":3},"later":[1],"buttons":[{"title":"Go","strong":true,"open":{"a":1}}],"rows":[
                {"head":"Lamps","note":"three"},
                {"id":"l","title":"Desk","sub":"on","note":"n","value":"62%","icon":"never-heard","tone":"loud","bar":7,"mark":0.5,"at":5,"press":1,"buttons":[{"title":"Off","press":{"off":1},"hold":true,"confirm":"Sure?","guarded":true,"danger":true}]},
                {"text":"a","as":"markdown","from":"other"},{"text":"b","from":"person"},{"text":"c","as":"poem"},
                {"numbers":[{"name":"Watt","value":12}]},{"bars":[{"name":"Mon","value":3.5,"said":"3 h"}]},
                {"id":"w","write":{"hint":"Message","lines":1,"send":"Send","press":{"say":1}},"most":80,"keep":true,"about":"x/1"},
                {"choose":{"id":"g","many":true,"own":true,"from":[{"id":"y","title":"Yes"},{"id":"n"}]},"chosen":["y"]},
                {"hologram":true},"no row",null]}""",
            ),
        )
        assertEquals(listOf(HeadRow::class, LineRow::class, WordsRow::class, WordsRow::class, WordsRow::class, NumbersRow::class, BarsRow::class, WriteRow::class, ChooseRow::class), view.rows.map { it::class })
        val line = view.rows[1] as LineRow
        assertEquals(ModTone.Plain, line.tone)
        assertEquals(1f, line.bar)
        assertEquals(5L, line.at)
        assertTrue(line.buttons.single().let { it.hold && it.guarded && it.danger && it.confirm == "Sure?" })
        assertEquals(listOf(false, true, false), view.rows.filterIsInstance<WordsRow>().map { it.mine })
        assertEquals(WordsLook.Plain, (view.rows[4] as WordsRow).look)
        assertEquals(listOf("Watt" to "12"), (view.rows[5] as NumbersRow).numbers)
        assertTrue((view.rows[7] as WriteRow).let { it.keep && it.most == 80 && it.about == "x/1" })
        assertEquals(listOf("Yes", "n"), (view.rows[8] as ChooseRow).from.map { it.title })
        assertTrue(view.now)
        assertEquals("x/1", view.about)
    }

    @Test
    fun aRowThatDidNotChangeIsTheOneThatIsThere() {
        val first = modView(said("""{"rows":[{"id":"a","text":"one"},{"id":"b","text":"two"}]}"""))
        val next = modView(said("""{"rows":[{"id":"c","text":"new"},{"same":"b"},{"id":"a","text":"one"},{"same":"gone"}]}"""), first.named())
        assertEquals(listOf("c", "b", "a"), next.rows.map { it.id })
        assertSame(first.rows[1], next.rows[1])
        assertSame(first.rows[0], next.rows[2])
        assertEquals(said("""{"rows":[{"id":"c","text":"new"},{"id":"b","text":"two"},{"id":"a","text":"one"}]}"""), next.written())
    }

    @Test
    fun aLineUnfoldsOnlyWithSomethingToOpen() {
        val rows = modView(said("""{"rows":[{"title":"a","here":true},{"title":"b","here":true,"open":{"b":1}},{"title":"c","here":"text","open":{"c":1}},{"title":"d","here":false,"open":{"d":1}},{"title":"e","open":{"e":1}}]}""")).rows.map { it as LineRow }
        assertEquals(listOf(false, true, true, false, false), rows.map { it.unfolds })
        assertEquals(listOf(null, null, "text", null, null), rows.map { it.replaces })
    }

    @Test
    fun wrongTypesAndNullsAreLikeMissingFields() {
        val view = modView(said("""{"title":null,"rows":[{"title":{"a":1},"at":"soon","buttons":7,"icon":null},{"write":{"hint":"Message"}},{"write":"x"},{"choose":3}],"problem":null,"buttons":null,"earlier":null}"""))
        assertEquals("", (view.rows.single() as LineRow).title)
        assertNull((view.rows.single() as LineRow).at)
        assertNull(view.problem)
        assertNull(view.earlier)
        assertFalse(view.now)
    }
}
