package com.projectgraphite.duet.feature.updates

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.UiText
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.security.MessageDigest

class UpdatesTest {
    private val apk = ByteArray(200_000) { (it * 31).toByte() }
    private val sha256 = MessageDigest.getInstance("SHA-256").digest(apk).joinToString("") { "%02x".format(it) }

    @Test
    fun versionsCompareByNumberAndDevelopmentBuildsNeverUpdate() {
        assertTrue(newer("1.3.2", "1.3.1"))
        assertTrue(newer("1.10.0", "1.9.9"))
        assertTrue(newer("2.0.0", "1.99.99"))
        assertFalse(newer("1.3.1", "1.3.1"))
        assertFalse(newer("1.3.0", "1.3.1"))
        assertFalse(newer("9.9.9", "0.0.0"))
        assertFalse(newer("1.3", "1.3.1"))
        assertFalse(newer("v1.3.2", "1.3.1"))
        assertFalse(newer("1.3.2-beta", "1.3.1"))
        assertFalse(newer("1.3.2", "dev"))
    }

    @Test
    fun theSizeLineShowsMegabytesReceivedOfTotal() {
        assertEquals(UiText(R.string.updates_size_line, listOf(1_300_000 / 1048576.0, 2_000_000 / 1048576.0)), sizeLine(1_300_000, 2_000_000))
        assertEquals(UiText(R.string.updates_size_line, listOf(0.0, 13_841_203 / 1048576.0)), sizeLine(0, 13_841_203))
    }

    @Test
    fun offersNeedASaneSizeAndHashAndKeepNotesPlain() {
        val good = offer(AppUpdate("1.3.2", 10, sha256.uppercase(), "Fixes\u0007 things\n" + "x".repeat(10_000)), "1.3.1")!!
        assertEquals(sha256, good.sha256)
        assertEquals(8_192 - 1, good.notes.length)
        assertTrue(good.notes.startsWith("Fixes things\n"))
        assertNull(offer(AppUpdate("1.3.2", 0, sha256), "1.3.1"))
        assertNull(offer(AppUpdate("1.3.2", 10, sha256.drop(1)), "1.3.1"))
        assertNull(offer(AppUpdate("1.3.2", 10, "z".repeat(64)), "1.3.1"))
        assertNull(offer(AppUpdate("1.3.1", 10, sha256), "1.3.1"))
    }

    @Test
    fun theHashCheckTakesExactlyTheSizeAndRefusesAnythingElse() {
        val output = ByteArrayOutputStream()
        var reported = 0L
        assertTrue(copyChecked(ByteArrayInputStream(apk + ByteArray(10)), output, apk.size.toLong(), sha256.uppercase()) { reported = it })
        assertArrayEquals(apk, output.toByteArray())
        assertEquals(apk.size.toLong(), reported)

        val tampered = apk.copyOf().also { it[1_000] = (it[1_000] + 1).toByte() }
        assertFalse(copyChecked(ByteArrayInputStream(tampered), ByteArrayOutputStream(), apk.size.toLong(), sha256) { })

        assertThrows(IOException::class.java) {
            copyChecked(ByteArrayInputStream(apk.copyOf(apk.size - 1)), ByteArrayOutputStream(), apk.size.toLong(), sha256) { }
        }
    }
}
