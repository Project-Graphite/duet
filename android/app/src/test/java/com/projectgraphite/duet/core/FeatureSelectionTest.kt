package com.projectgraphite.duet.core

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import com.projectgraphite.duet.R
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Test

class FeatureSelectionTest {
    private val screen = FeatureChoice("screen", R.string.choice_screen, listOf(String::class.java))
    private val files = FeatureChoice("files", R.string.choice_files, listOf(Int::class.java))
    private val clipboard = FeatureChoice("clipboard", R.string.choice_clipboard, listOf(Int::class.java, Long::class.java))
    private val choices = listOf(screen, files, clipboard)

    @Test
    fun everythingIsIncludedWhileTheModeIsOff() {
        val off = FeatureSelection(selected = setOf("screen"))
        assertTrue(choices.all(off::includes))
        assertTrue(off.includes(null))
    }

    @Test
    fun onlySelectedChoicesAndFeaturesWithoutAChoiceAreIncludedWhileTheModeIsOn() {
        val limited = FeatureSelection(only = true, selected = setOf("screen", "futureFeature"))
        assertTrue(limited.includes(screen))
        assertFalse(limited.includes(files))
        assertTrue(limited.includes(null))
    }

    @Test
    fun turningTheModeOnWithNothingSelectedSelectsEverything() {
        val limited = FeatureSelection().limited(true, choices, 1_000)
        assertEquals(FeatureSelection(true, setOf("screen", "files", "clipboard"), 1_000), limited)
        assertEquals(setOf("files"), FeatureSelection(selected = setOf("files")).limited(true, choices, 1_000).selected)
        assertEquals(FeatureSelection(false, setOf("screen", "files", "clipboard"), 1_001), limited.limited(false, choices, 500))
    }

    @Test
    fun selectingKeepsTheOtherChoicesAndAlwaysMovesTheTimeForward() {
        val start = FeatureSelection(true, setOf("screen", "futureFeature"), 5_000)
        assertEquals(FeatureSelection(true, setOf("screen", "futureFeature", "files"), 5_001), start.selecting(files, true, 100))
        assertEquals(FeatureSelection(true, setOf("futureFeature"), 9_000), start.selecting(screen, false, 9_000))
    }

    @Test
    fun theNewerSelectionWinsAndATieKeepsTheLocalOne() {
        val local = FeatureSelection(true, setOf("screen"), 2_000)
        val newer = FeatureSelection(false, emptySet(), 2_001)
        assertSame(newer, local.newest(newer))
        assertSame(local, local.newest(FeatureSelection(false, emptySet(), 1_999)))
        assertSame(local, local.newest(FeatureSelection(false, emptySet(), 2_000)))
    }

    @Test
    fun anEntryPointStaysWhileAnyChoiceThatUsesItIsIncluded() {
        assertEquals(
            mapOf<Class<*>, Boolean>(String::class.java to false, Int::class.java to true, Long::class.java to true),
            entryPoints(choices, FeatureSelection(true, setOf("clipboard"), 1)),
        )
        assertEquals(
            mapOf<Class<*>, Boolean>(String::class.java to true, Int::class.java to false, Long::class.java to false),
            entryPoints(choices, FeatureSelection(true, setOf("screen"), 1)),
        )
        assertTrue(entryPoints(choices, FeatureSelection(false, emptySet(), 1)).values.all { it })
    }

    @Test
    fun theWireMessageRoundTripsAndReadsThePcsForm() {
        val sent = FeatureSelection(true, setOf("audio", "messages"), 1_764_770_000_000)
        assertEquals("""{"only":true,"selected":["audio","messages"],"changed":1764770000000,"t":"features"}""", DuetJson.encodeToString(sent))
        val (type, body) = parseMessage("""{"t":"features","only":true,"selected":["audio","messages"],"changed":1764770000000}""")!!
        assertEquals("features", type)
        assertEquals(sent, body.decode<FeatureSelection>())
    }
}
