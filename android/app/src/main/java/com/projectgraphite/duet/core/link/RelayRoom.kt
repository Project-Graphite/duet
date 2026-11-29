package com.projectgraphite.duet.core.link

import java.util.Base64
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

internal val RELAY_ROOM = Regex("[0-9a-f]{64}")

internal fun relayRoom(tokenHash: String): String =
    Mac.getInstance("HmacSHA256").run {
        init(SecretKeySpec(Base64.getDecoder().decode(tokenHash), "HmacSHA256"))
        doFinal("duet-relay-room-v1".toByteArray(Charsets.US_ASCII)).joinToString("") { "%02x".format(it) }
    }
