package com.projectgraphite.duet.protocol

import java.nio.ByteBuffer
import java.security.MessageDigest
import java.util.Locale

object PairingCode {
    fun compute(certificate: ByteArray, nonce: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256").run {
            update(certificate)
            update(nonce)
            digest()
        }
        val value = ByteBuffer.wrap(digest, 0, 4).int.toLong() and 0xFFFFFFFFL
        return String.format(Locale.ROOT, "%06d", value % 1_000_000)
    }
}
