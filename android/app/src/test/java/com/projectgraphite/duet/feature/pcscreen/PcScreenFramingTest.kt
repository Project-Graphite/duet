package com.projectgraphite.duet.feature.pcscreen

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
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
            assertEquals("Fit to screen", it.title)
            assertEquals("180%", it.value)
            assertEquals(1f, it.target, 0f)
        }
        pcFitRow(PcFramingInfo(1f, 2.2f))!!.let {
            assertEquals("Fill view", it.title)
            assertEquals("Fit", it.value)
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
    fun openKeyboardNeverResizesThePictureAndKeepsTheCursorAboveTheStrip() {
        val view = viewport(2400, 1080, 2560, 1440)
        val fitWidth = view.fitPictureWidth
        view.openKeyboard(500, 0.5f, 0.95f, 24f)
        assertEquals(fitWidth, view.fitPictureWidth, 0f)
        assertEquals(2400, view.width)
        assertEquals(1080, view.height)
        assertEquals(580, view.visibleHeight)
        assertEquals(PcScreenViewport.KEYBOARD_MIN_ZOOM, view.zoom, 0.0001f)
        assertEquals(580f - 24f, view.top + 0.95f * view.pictureHeight, 0.5f)
        assertTrue(view.pictureWidth >= view.width)
    }

    @Test
    fun portraitPhoneKeepsItsZoomWhenTheKeyboardOpensAndRestoresTheViewWhenItCloses() {
        val view = viewport(1080, 2400, 1920, 1080)
        view.frame(2.2f, 0.7f, 0.5f)
        val (zoom, left, top) = Triple(view.zoom, view.left, view.top)
        view.openKeyboard(1200, 0.7f, 0.9f, 24f)
        assertEquals(zoom, view.zoom, 0f)
        assertEquals(1200, view.bottomInset)
        view.closeKeyboard()
        assertEquals(0, view.bottomInset)
        assertEquals(zoom, view.zoom, 0f)
        assertEquals(left, view.left, 0.01f)
        assertEquals(top, view.top, 0.01f)
    }

    @Test
    fun landscapeZoomIsRestoredAfterTheKeyboardBump() {
        val view = viewport(2400, 1080, 2560, 1440)
        view.openKeyboard(500, 0.5f, 0.5f, 24f)
        view.closeKeyboard()
        assertEquals(1f, view.zoom, 0f)
        assertEquals(0f, view.top, 0.01f)
    }

    @Test
    fun aLandscapeSessionAlreadyZoomedPastTheMinimumIsNotBumped() {
        val view = viewport(2400, 1080, 2560, 1440)
        view.frame(2f, 0.5f, 0.5f)
        view.openKeyboard(500, 0.5f, 0.5f, 24f)
        assertEquals(2f, view.zoom, 0f)
    }

    @Test
    fun reframingWhileTheKeyboardIsOpenDropsTheSavedViewOfTheOtherOrientation() {
        val view = viewport(1080, 2400, 1080, 1920)
        view.openKeyboard(1200, 0.5f, 0.5f, 24f)
        view.resize(2400, 1080, 1080, 1920)
        val framed = pcDefaultZoom(2400f, 1080f, view.fitPictureWidth, view.fitPictureHeight)
        view.frame(framed, 0.5f, 0.5f)
        val left = view.left
        val top = view.top
        view.closeKeyboard()
        assertEquals(framed, view.zoom, 0f)
        assertEquals(left, view.left, 0.01f)
        assertEquals(top, view.top, 0.01f)
    }
}
