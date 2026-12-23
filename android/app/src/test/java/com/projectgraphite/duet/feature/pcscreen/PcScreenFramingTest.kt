package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class PcScreenFramingTest {
    private fun viewport(width: Int, height: Int, pictureWidth: Int, pictureHeight: Int) =
        PcScreenViewport().apply { resize(width, height, pictureWidth, pictureHeight) }

    private fun defaultZoom(width: Int, height: Int, pictureWidth: Int, pictureHeight: Int) =
        viewport(width, height, pictureWidth, pictureHeight).let {
            pcDefaultZoom(width.toFloat(), height.toFloat(), it.fitPictureWidth, it.fitPictureHeight)
        }

    @Test
    fun sameOrientationFitsTheWholeMonitor() {
        assertEquals(1f, defaultZoom(2400, 1080, 2560, 1440), 0f)
        assertEquals(1f, defaultZoom(1080, 2400, 1080, 1920), 0f)
    }

    @Test
    fun landscapeMonitorOnPortraitPhoneFillsAboutSixtyTwoPercentOfTheHeightWithinTheClamp() {
        val view = viewport(1080, 2400, 1920, 1080)
        assertEquals(607.5f, view.fitPictureHeight, 0.01f)
        assertEquals(2.2f, defaultZoom(1080, 2400, 1920, 1080), 0f)
        assertEquals(1.6f, defaultZoom(1000, 1100, 1920, 1080), 0f)
        assertEquals(1800 * 0.62f / 607.5f, defaultZoom(1080, 1800, 1920, 1080), 0.001f)
    }

    @Test
    fun portraitMonitorOnLandscapePhoneFillsAboutFiftyFivePercentOfTheWidthUpToTwoTimes() {
        assertEquals(2f, defaultZoom(2400, 1080, 1080, 1920), 0f)
        val narrow = viewport(1200, 1000, 500, 1000)
        assertEquals(1.32f, pcDefaultZoom(1200f, 1000f, narrow.fitPictureWidth, narrow.fitPictureHeight), 0.001f)
    }

    @Test
    fun fillZoomOfAMatchingOrientationCoversTheView() {
        val view = viewport(2400, 1080, 1920, 1080)
        assertEquals(2400f / 1920f, pcFillZoom(2400f, 1080f, view.fitPictureWidth, view.fitPictureHeight), 0.001f)
        val exact = viewport(1920, 1080, 1920, 1080)
        assertEquals(1f, pcFillZoom(1920f, 1080f, exact.fitPictureWidth, exact.fitPictureHeight), 0f)
    }

    @Test
    fun fitRowOffersFitWhenZoomedAndFillWhenFitAndHidesWhenThereIsNothingToFill() {
        pcFitRow(PcFramingInfo(1.8f, 2.2f))!!.let {
            assertEquals(UiText(R.string.pcscreen_fit_to_screen), it.title)
            assertEquals(UiText(R.string.pcscreen_percent, listOf(180)), it.value)
            assertEquals(1f, it.target, 0f)
        }
        pcFitRow(PcFramingInfo(1f, 2.2f))!!.let {
            assertEquals(UiText(R.string.pcscreen_fill_view), it.title)
            assertEquals(UiText(R.string.pcscreen_fit), it.value)
            assertEquals(2.2f, it.target, 0f)
        }
        assertNull(pcFitRow(PcFramingInfo(1f, 1f)))
    }

    @Test
    fun framingCentresOnTheCursorAndClampsToThePicture() {
        val view = viewport(1000, 2000, 2000, 1000)
        view.frame(2f, 0.5f, 0.5f)
        assertEquals(-500f, view.left, 0.01f)
        assertEquals(500f, view.top, 0.01f)
        view.frame(2f, 0f, 0.5f)
        assertEquals(0f, view.left, 0.01f)
        view.frame(2f, 1f, 0.5f)
        assertEquals(-1000f, view.left, 0.01f)
    }

    @Test
    fun followKeepsTheCursorInsideTheMarginWhenZoomedIn() {
        val view = viewport(1000, 1000, 1000, 1000)
        view.frame(3f, 0.5f, 0.5f)
        view.follow(0.9f, 0.5f, 48f)
        assertEquals(1000f - 48f, view.left + 0.9f * view.pictureWidth, 0.01f)
        view.follow(0.1f, 0.1f, 48f)
        assertEquals(48f, view.left + 0.1f * view.pictureWidth, 0.01f)
        assertEquals(48f, view.top + 0.1f * view.pictureHeight, 0.01f)
    }

    @Test
    fun followDoesNothingWhenTheWholePictureIsVisible() {
        val view = viewport(1000, 1000, 1000, 1000)
        view.follow(0.99f, 0.99f, 48f)
        assertEquals(0f, view.left, 0f)
        assertEquals(0f, view.top, 0f)
    }

    @Test
    fun openingTheKeyboardKeepsLandscapeGeometryInPlace() {
        val view = viewport(2400, 1080, 2560, 1440)
        val fitWidth = view.fitPictureWidth
        val position = view.left to view.top
        view.keyboardInset(500)
        assertEquals(fitWidth, view.fitPictureWidth, 0f)
        assertEquals(2400, view.width)
        assertEquals(1080, view.height)
        assertEquals(580, view.visibleHeight)
        assertEquals(1f, view.zoom, 0f)
        assertEquals(position, view.left to view.top)
    }

    @Test
    fun portraitPhoneKeepsItsFramingWhileTheKeyboardAnimates() {
        val view = viewport(1080, 2400, 1920, 1080)
        view.frame(2.2f, 0.7f, 0.5f)
        val (zoom, left, top) = Triple(view.zoom, view.left, view.top)
        view.keyboardInset(1200)
        assertEquals(zoom, view.zoom, 0f)
        assertEquals(1200, view.bottomInset)
        assertEquals(left, view.left, 0.01f)
        assertEquals(top, view.top, 0.01f)
        view.keyboardInset(0)
        assertEquals(0, view.bottomInset)
        assertEquals(zoom, view.zoom, 0f)
        assertEquals(left, view.left, 0.01f)
        assertEquals(top, view.top, 0.01f)
    }

    @Test
    fun keyboardInsetDoesNotChangeTheFitCenter() {
        val view = viewport(2400, 1080, 2560, 1440)
        view.keyboardInset(500)
        view.frame(1f, 0.5f, 0.5f)
        assertEquals(1f, view.zoom, 0f)
        assertEquals(0f, view.top, 0.01f)
    }

    @Test
    fun closingTheKeyboardPreservesAUserZoom() {
        val view = viewport(2400, 1080, 2560, 1440)
        view.keyboardInset(500)
        view.frame(2f, 0.5f, 0.5f)
        view.keyboardInset(0)
        assertEquals(2f, view.zoom, 0f)
    }

    @Test
    fun closingTheKeyboardKeepsFramingAfterRotation() {
        val view = viewport(1080, 2400, 1080, 1920)
        view.keyboardInset(1200)
        view.resize(2400, 1080, 1080, 1920)
        val framed = pcDefaultZoom(2400f, 1080f, view.fitPictureWidth, view.fitPictureHeight)
        view.frame(framed, 0.5f, 0.5f)
        val left = view.left
        val top = view.top
        view.keyboardInset(0)
        assertEquals(framed, view.zoom, 0f)
        assertEquals(left, view.left, 0.01f)
        assertEquals(top, view.top, 0.01f)
    }

    private val primary = PcMonitor("a", "Display 1", 2560, 1440, true)
    private val portrait = PcMonitor("b", "Display 2", 1440, 2560, false, -1440, 0)
    private val strip = PcMonitor("c", "Display 9", 1920, 464, false, -3360, 1920)

    @Test
    fun combinedDisplaysKeepTheirPlacesInThePicture() {
        val layout = requireNotNull(pcLayout(listOf(primary, portrait, strip)))
        assertEquals(5920, layout.width)
        assertEquals(2560, layout.height)
        assertEquals(layout.regions[0], layout.home)
        assertEquals(3360f / 5920, layout.home.left, 0.0001f)
        assertEquals(1f, layout.home.right, 0f)
        assertEquals(1440f / 2560, layout.home.bottom, 0.0001f)
        assertEquals(layout.regions[1].right, layout.home.left, 0f)
        assertEquals(0f, layout.regions[2].left, 0f)
        assertEquals(0.75f, layout.regions[2].top, 0f)
        val alone = requireNotNull(pcLayout(listOf(portrait)))
        assertEquals(0f, alone.home.left, 0f)
        assertEquals(1f, alone.home.right, 0f)
        assertEquals(1f, alone.home.bottom, 0f)
        assertNull(pcLayout(emptyList()))
    }

    @Test
    fun displaysAreShownTogetherOnlyWhenThePcCanAndHiddenOnesAreLeftOut() {
        val all = listOf(portrait, primary, strip)
        assertEquals(listOf("b", "a", "c"), pcDefaultMonitors(all, true, emptySet()))
        assertEquals(listOf("b", "a"), pcDefaultMonitors(all, true, setOf("c")))
        assertEquals(listOf("a"), pcDefaultMonitors(all, true, setOf("a", "b", "c")))
        assertEquals(listOf("a"), pcDefaultMonitors(all, false, emptySet()))
        assertEquals(emptyList<String>(), pcDefaultMonitors(emptyList(), true, emptySet()))
        assertEquals(listOf(primary, portrait, strip), pcShownMonitors(all, true, listOf("c", "b", "a")))
        assertEquals(listOf(primary), pcShownMonitors(all, false, listOf("b", "a")))
        assertEquals(emptyList<PcMonitor>(), pcShownMonitors(all, true, listOf("a", "gone")))
    }

    @Test
    fun theSharpnessPresetAppliesToTheLargestDisplayOfACombinedPicture() {
        val together = listOf(primary, portrait, strip)
        val layout = requireNotNull(pcLayout(together))
        assertEquals(1920, pcStreamSide(1920, requireNotNull(pcLayout(listOf(primary))), listOf(primary), 3840))
        assertEquals(3840, pcStreamSide(1920, layout, together, 3840))
        assertEquals(2960, pcStreamSide(1280, layout, together, 3840))
        assertEquals(1280, pcStreamSide(1920, layout, together, 1280))
        assertEquals(3840, pcStreamSide(null, layout, together, 3840))
    }

    @Test
    fun displaysAreDrawnWhereTheyStandOnTheDeskOrSideBySideWhenThePcDoesNotSayWhere() {
        val main = PcMonitor("1", "Display 1", 2560, 1440, true)
        val left = PcMonitor("2", "Display 2", 1080, 1920, false, -1080, -200)
        val desk = pcDesk(listOf(main, left))
        assertEquals(listOf(3640, 1920), listOf(desk.width, desk.height))
        assertEquals(listOf(1080 to 200, 0 to 0), desk.places)
        val unplaced = pcDesk(listOf(main, left.copy(x = 0, y = 0)))
        assertEquals(listOf(3640, 1920), listOf(unplaced.width, unplaced.height))
        assertEquals(listOf(0 to 0, 2560 to 0), unplaced.places)
    }
}
