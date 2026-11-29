package com.projectgraphite.duet.core.link

import org.junit.Assert.assertEquals
import org.junit.Test
import java.security.MessageDigest
import java.util.Base64

class RelayRoomTest {
    @Test
    fun roomMatchesTheSharedVector() {
        val hash = MessageDigest.getInstance("SHA-256").digest(ByteArray(32) { it.toByte() })
        val stored = Base64.getEncoder().encodeToString(hash)
        assertEquals("Yw3NKWbEM2aRElRIu7JbT/QSpJxzLbLIq8G4WBvXEN0=", stored)
        assertEquals("1660a02cdfcd9a41465338065b4b6f29068e74bc380b720fc06f87e460106572", relayRoom(stored))
    }
}
