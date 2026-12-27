package com.projectgraphite.duet.feature.mods

import kotlinx.serialization.json.JsonElement
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertSame
import org.junit.Test

class ModPlacesTest {
    private val places = ModPlaces()
    private val talk = ModPlace("agents", with = said("""{"session":"a"}"""))
    private val list = ModPlace("agents", "sessions")

    private fun rows(place: ModPlace) = places.contents.value.getValue(place).rows.map { it.id }

    @Test
    fun aViewHasANewNumberEachTimeItComesOnTheScreen() {
        places.show(list)
        places.show(talk)
        places.show(list)
        assertEquals(listOf(ShownView(1, "agents", "sessions", null), ShownView(2, "agents", null, talk.with)), places.shown.value)
        places.hide(list)
        assertEquals(listOf(1L, 2L), places.shown.value.map { it.id })
        places.hide(list)
        assertEquals(listOf(2L), places.shown.value.map { it.id })
        places.show(list)
        assertEquals(listOf(2L, 3L), places.shown.value.map { it.id })
        places.again()
        assertEquals(listOf(4L, 5L), places.shown.value.map { it.id })
        assertNull(places.receive(3, said("""{"rows":[]}""")))
    }

    @Test
    fun aPlaceAskedForAgainKeepsWhatItShowsAndAFreshOneDoesNot() {
        places.show(list)
        places.show(talk)
        places.receive(1, said("""{"rows":[{"id":"a","text":"one"}]}"""))
        places.again { it == list }
        assertEquals(listOf(3L, 2L), places.shown.value.map { it.id })
        assertEquals(listOf("a"), rows(list))
        places.afresh(list)
        assertEquals(listOf(4L, 2L), places.shown.value.map { it.id })
        assertNull(places.contents.value[list])
    }

    @Test
    fun rowsBelongToTheirNumberAndNotToWhatAnAnswerPutThere() {
        places.show(list)
        places.receive(1, said("""{"rows":[{"id":"a","text":"one"},{"id":"b","text":"two"}]}"""))
        places.replace(list, modView(said("""{"rows":[{"id":"x","text":"instead"}]}""")))
        assertEquals(listOf("x"), rows(list))
        places.receive(1, said("""{"rows":[{"same":"a"},{"same":"b"},{"id":"c","text":"three"}]}"""))
        assertEquals(listOf("a", "b", "c"), rows(list))
    }

    @Test
    fun earlierRowsStayWhileTheRowUnderThemIsThere() {
        places.show(talk)
        places.receive(1, said("""{"earlier":{"before":5},"rows":[{"id":"5","text":"five"},{"id":"6","text":"six"}]}"""))
        val asked = places.contents.value.getValue(talk).earlier!!
        places.precede(talk, asked, modView(said("""{"earlier":{"before":3},"rows":[{"id":"3","text":"three"},{"id":"4","text":"four"}]}""")))
        places.precede(talk, asked, modView(said("""{"rows":[{"id":"late","text":"twice"}]}""")))
        assertEquals(listOf("3", "4", "5", "6"), rows(talk))
        places.precede(talk, said("""{"before":3}"""), modView(said("""{"rows":[{"id":"1","text":"one"}]}""")))
        places.receive(1, said("""{"earlier":{"before":5},"rows":[{"same":"5"},{"same":"6"},{"id":"7","text":"seven"}]}"""))
        assertEquals(listOf("1", "3", "4", "5", "6", "7"), rows(talk))
        assertNull(places.contents.value.getValue(talk).earlier)
        places.receive(1, said("""{"earlier":{"before":6},"rows":[{"same":"6"},{"same":"7"}]}"""))
        assertEquals(listOf("6", "7"), rows(talk))
        assertEquals(said("""{"before":6}""") as JsonElement, places.contents.value.getValue(talk).earlier)
    }

    @Test
    fun viewsOfModsThatAreGoneAreForgottenAndKeptOnesComeBack() {
        places.show(list)
        places.receive(1, said("""{"rows":[{"id":"a","text":"one"}]}"""))
        val saved = places.saved()
        places.keepOnly(setOf("lamp"))
        assertEquals(emptyMap<ModPlace, PlaceContent>(), places.contents.value)
        places.load(saved)
        assertEquals(listOf("a"), rows(list))
        val now = places.contents.value.getValue(list)
        places.load(saved)
        assertSame(now, places.contents.value.getValue(list))
    }
}
