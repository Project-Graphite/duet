package com.projectgraphite.duet.core.protocol

import java.nio.ByteBuffer
import java.security.MessageDigest
import java.util.Locale

object PairingCode {
    fun compute(certificate: ByteArray, pcNonce: ByteArray, phoneNonce: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256").run {
            update(certificate)
            update(pcNonce)
            update(phoneNonce)
            digest()
        }
        val value = ByteBuffer.wrap(digest, 0, 4).int.toLong() and 0xFFFFFFFFL
        return String.format(Locale.ROOT, "%06d", value % 1_000_000)
    }

    fun revealMatches(commit: ByteArray, pcNonce: ByteArray): Boolean =
        MessageDigest.isEqual(MessageDigest.getInstance("SHA-256").digest(pcNonce), commit)
}
