package com.projectgraphite.duet.feature.storage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.nio.file.Files

class StoragePathsTest {
    @Test
    fun pathsCannotClimbOutOrReachAppPrivateFolders() {
        assertEquals(listOf("DCIM", "Camera"), segments("/DCIM//Camera/"))
        assertEquals(emptyList<String>(), segments("/"))
        assertNull(segments("/DCIM/../.."))
        assertNull(segments("./x"))
        assertNull(segments("a\\b"))
        assertNull(segments("a\u0000b"))
        assertNull(segments("/Android/data/com.example"))
        assertNull(segments("android/OBB"))
        assertEquals(listOf("Android", "media"), segments("Android/media"))
    }

    @Test
    fun namesAreSingleSegments() {
        assertTrue(validName("Holiday.jpg"))
        assertFalse(validName("a/b"))
        assertFalse(validName(".."))
        assertFalse(validName(""))
    }

    @Test
    fun resolvingStaysUnderTheRootAndRecycledNamesDoNotCollide() {
        val root = Files.createTempDirectory("duet").toFile()
        try {
            assertEquals(File(root, "Download").canonicalFile, resolve(root, "/Download")?.canonicalFile)
            assertEquals(root.canonicalFile, resolve(root, "/")?.canonicalFile)
            assertNull(resolve(root, "/../etc"))
            val bin = File(root, RECYCLE).apply { mkdirs() }
            File(bin, "a.txt").writeText("x")
            assertEquals("a.txt (1)", recycled(bin, "a.txt").name)
            assertEquals("b.txt", recycled(bin, "b.txt").name)
        } finally {
            root.deleteRecursively()
        }
    }

    @Test
    fun androidIsProtectedTheRecycleBinDeletesForRealAndListingsPage() {
        assertTrue(protected(listOf("Android")))
        assertTrue(protected(listOf("android", "media")))
        assertFalse(protected(listOf("Download")))
        assertTrue(inRecycle(listOf(RECYCLE, "a.txt")))
        assertFalse(inRecycle(listOf(RECYCLE)))
        assertEquals(0 until 500, page(1_200, null, 500))
        assertEquals(1_000 until 1_200, page(1_200, "1000", 500))
        assertEquals(0 until 1_000, page(5_000, null, 9_999))
        assertNull(page(10, "11", 5))
        assertNull(page(10, "x", 5))
    }
}