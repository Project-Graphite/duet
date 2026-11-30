package com.projectgraphite.duet.feature.photos

import android.Manifest
import android.os.Build
import com.projectgraphite.duet.core.protocol.DuetJson
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PhotosMediaTest {
    @Test
    fun permissionsMatchEachApiLevel() {
        assertEquals(listOf(Manifest.permission.READ_EXTERNAL_STORAGE), photoPermissions(Build.VERSION_CODES.O))
        assertEquals(listOf(Manifest.permission.READ_EXTERNAL_STORAGE), photoPermissions(Build.VERSION_CODES.S_V2))
        assertEquals(
            listOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO),
            photoPermissions(Build.VERSION_CODES.TIRAMISU),
        )
        assertEquals(
            listOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO, Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED),
            photoPermissions(Build.VERSION_CODES.UPSIDE_DOWN_CAKE),
        )
        assertEquals(
            listOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO, Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED),
            photoPermissions(35),
        )
    }

    @Test
    fun accessHandlesLegacyFullAndPartialPermissions() {
        val legacyDenied = photoAccess(Build.VERSION_CODES.S_V2) { false }
        assertEquals(PhotoAccess(false, false, false), legacyDenied)
        assertFalse(legacyDenied.allowed)

        val legacyGranted = photoAccess(Build.VERSION_CODES.S_V2) { it == Manifest.permission.READ_EXTERNAL_STORAGE }
        assertEquals(PhotoAccess(true, true, false), legacyGranted)
        assertTrue(legacyGranted.allowed)

        assertEquals(PhotoAccess(false, false, false), photoAccess(Build.VERSION_CODES.TIRAMISU) { false })
        assertEquals(
            PhotoAccess(true, false, false),
            photoAccess(Build.VERSION_CODES.TIRAMISU) { it == Manifest.permission.READ_MEDIA_IMAGES },
        )
        assertEquals(
            PhotoAccess(false, true, false),
            photoAccess(Build.VERSION_CODES.TIRAMISU) { it == Manifest.permission.READ_MEDIA_VIDEO },
        )
        assertEquals(
            PhotoAccess(true, true, false),
            photoAccess(Build.VERSION_CODES.TIRAMISU) { it == Manifest.permission.READ_MEDIA_IMAGES || it == Manifest.permission.READ_MEDIA_VIDEO },
        )

        assertEquals(PhotoAccess(false, false, false), photoAccess(Build.VERSION_CODES.UPSIDE_DOWN_CAKE) { false })
        val partial = photoAccess(Build.VERSION_CODES.UPSIDE_DOWN_CAKE) { it == Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED }
        assertEquals(PhotoAccess(true, true, true), partial)
        assertTrue(partial.allowed)

        val full = photoAccess(Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            it == Manifest.permission.READ_MEDIA_IMAGES || it == Manifest.permission.READ_MEDIA_VIDEO || it == Manifest.permission.READ_MEDIA_VISUAL_USER_SELECTED
        }
        assertEquals(PhotoAccess(true, true, false), full)
        assertEquals(
            PhotoAccess(true, false, false),
            photoAccess(Build.VERSION_CODES.UPSIDE_DOWN_CAKE) { it == Manifest.permission.READ_MEDIA_IMAGES },
        )
    }

    @Test
    fun photoItemsCarryKindAndVideoDurationOnTheWire() {
        val image = imagePhoto(10L, 1_700_000_000_000L, 1_700_000_000L, 4000, 3000, "image/jpeg", 2048L, "DCIM/Camera/")
        val screenshot = imagePhoto(12L, 0L, 1_700_000_002L, 1080, 2400, "image/png", 4096L, "Pictures/Screenshots/")
        val video = videoPhoto(11L, 1_700_000_005_000L, 1_700_000_005L, 1920, 1080, "video/mp4", 98765L, 15_200L)
        val clampedVideo = videoPhoto(13L, 0L, 1_700_000_006L, 1280, 720, "video/mp4", 1234L, -50L)

        assertEquals(PHOTO_KIND_IMAGE, image.kind)
        assertNull(image.durationMs)
        assertFalse(image.screenshot)
        assertTrue(screenshot.screenshot)
        assertEquals(1_700_000_002_000L, screenshot.date)

        assertEquals(PHOTO_KIND_VIDEO, video.kind)
        assertEquals(15_200L, video.durationMs)
        assertFalse(video.screenshot)
        assertEquals(0L, clampedVideo.durationMs)
        assertEquals(1_700_000_006_000L, clampedVideo.date)

        assertEquals(
            """{"id":"10","date":1700000000000,"width":4000,"height":3000,"mime":"image/jpeg","size":2048,"screenshot":false,"kind":"image"}""",
            DuetJson.encodeToString(image),
        )
        assertEquals(
            """{"id":"11","date":1700000005000,"width":1920,"height":1080,"mime":"video/mp4","size":98765,"screenshot":false,"kind":"video","durationMs":15200}""",
            DuetJson.encodeToString(video),
        )
        assertEquals(
            """{"id":"13","date":1700000006000,"width":1280,"height":720,"mime":"video/mp4","size":1234,"screenshot":false,"kind":"video","durationMs":0}""",
            DuetJson.encodeToString(clampedVideo),
        )
        assertEquals(
            """{"request":3,"items":[{"id":"11","date":1700000005000,"width":1920,"height":1080,"mime":"video/mp4","size":98765,"screenshot":false,"kind":"video","durationMs":15200},{"id":"10","date":1700000000000,"width":4000,"height":3000,"mime":"image/jpeg","size":2048,"screenshot":false,"kind":"image"}],"next":"1700000000:0:10","error":null,"t":"photoList"}""",
            DuetJson.encodeToString(PhotoList(3, listOf(video, image), "1700000000:0:10")),
        )
        assertEquals(
            """{"id":"12","screenshot":true,"kind":"image","t":"photoNew"}""",
            DuetJson.encodeToString(PhotoNew("12", true)),
        )
        assertEquals(
            """{"id":"11","screenshot":false,"kind":"video","durationMs":15200,"t":"photoNew"}""",
            DuetJson.encodeToString(PhotoNew("11", false, PHOTO_KIND_VIDEO, 15_200L)),
        )

        val legacy = DuetJson.decodeFromString<Photo>(
            """{"id":"10","date":1700000000000,"width":4000,"height":3000,"mime":"image/jpeg","size":2048,"screenshot":false}""",
        )
        assertEquals(PHOTO_KIND_IMAGE, legacy.kind)
        assertNull(legacy.durationMs)
    }

    @Test
    fun mergingPagesImagesAndVideosNewestFirst() {
        val images = listOf(
            PagedPhoto(300L, 10L, imagePhoto(10L, 300_000L, 300L, 4000, 3000, "image/jpeg", 100L, "DCIM/Camera/")),
            PagedPhoto(200L, 8L, imagePhoto(8L, 200_000L, 200L, 4000, 3000, "image/jpeg", 100L, "DCIM/Camera/")),
            PagedPhoto(100L, 4L, imagePhoto(4L, 100_000L, 100L, 4000, 3000, "image/jpeg", 100L, "DCIM/Camera/")),
        )
        val videos = listOf(
            PagedPhoto(250L, 9L, videoPhoto(9L, 250_000L, 250L, 1920, 1080, "video/mp4", 500L, 8_000L)),
            PagedPhoto(200L, 11L, videoPhoto(11L, 200_000L, 200L, 1920, 1080, "video/mp4", 500L, 12_000L)),
            PagedPhoto(50L, 2L, videoPhoto(2L, 50_000L, 50L, 1920, 1080, "video/mp4", 500L, 3_000L)),
        )

        val (first, cursor) = mergePhotoPage(images, videos, 3)
        assertEquals(listOf("10", "9", "11"), first.map(Photo::id))
        assertEquals(listOf(PHOTO_KIND_IMAGE, PHOTO_KIND_VIDEO, PHOTO_KIND_VIDEO), first.map(Photo::kind))
        assertEquals(listOf(null, 8_000L, 12_000L), first.map(Photo::durationMs))
        val after = cursor!!
        assertEquals("200:0:11", after.toString())

        val (second, end) = mergePhotoPage(
            images.filter { it.added < after.date || (it.added == after.date && it.id < after.id) },
            videos.filter { it.added < after.date || (it.added == after.date && it.id < after.id) },
            3,
        )
        assertEquals(listOf("8", "4", "2"), second.map(Photo::id))
        assertEquals(listOf(PHOTO_KIND_IMAGE, PHOTO_KIND_IMAGE, PHOTO_KIND_VIDEO), second.map(Photo::kind))
        assertNull(end)
    }
}
