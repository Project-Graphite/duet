package com.projectgraphite.duet.core.link

import android.content.Context
import android.util.Log
import com.projectgraphite.duet.core.DuetNotifications
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.TlsIdentity
import com.projectgraphite.duet.core.TrustStore
import com.projectgraphite.duet.core.protocol.PairNonce
import com.projectgraphite.duet.core.protocol.PairRequest
import com.projectgraphite.duet.core.protocol.PairReveal
import com.projectgraphite.duet.core.protocol.Paired
import com.projectgraphite.duet.core.protocol.PairingCode
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.io.InputStream
import java.io.OutputStream
import java.net.SocketTimeoutException
import java.security.SecureRandom
import java.util.Base64
import java.util.concurrent.atomic.AtomicReference
import javax.net.ssl.SSLSocket

data class PendingPairing(val pcId: String, val pcName: String, val code: String, val handover: Boolean = false) {
    val formattedCode: String get() = code.chunked(3).joinToString(" ")
}

class Pairing(private val context: Context, private val trust: TrustStore) {
    private val _pendingPairing = MutableStateFlow<PendingPairing?>(null)
    val pendingPairing: StateFlow<PendingPairing?> = _pendingPairing.asStateFlow()

    private val random = SecureRandom()
    private val pairingDecision = AtomicReference<CompletableDeferred<Decision>?>(null)
    @Volatile private var pairingQuietUntil = 0L
    @Volatile private var outdatedPcNoticeAt = 0L

    fun decide(accept: Boolean) {
        pairingDecision.get()?.complete(Decision(accept, if (accept) "accepted on the phone" else "declined on the phone"))
    }

    fun cancel() {
        pairingDecision.get()?.complete(Decision(false, "cancelled because the service stopped"))
        _pendingPairing.value = null
        DuetNotifications.cancelPairing(context)
    }

    fun reveal(input: InputStream, output: OutputStream, request: PairRequest): PendingPairing? {
        if (request.commit == null) {
            if (System.currentTimeMillis() - outdatedPcNoticeAt >= PAIRING_QUIET_MILLIS) {
                outdatedPcNoticeAt = System.currentTimeMillis()
                DuetNotifications.showOutdatedPc(context, request.pcName)
            }
            return malformed(request, "the PC runs an older Duet without a commit")
        }
        val commit = runCatching { Base64.getDecoder().decode(request.commit) }.getOrNull() ?: return malformed(request, "the commit is not base64")
        val phoneNonce = ByteArray(16).also(random::nextBytes)
        output.writeMessage(PairNonce(Base64.getEncoder().encodeToString(phoneNonce)))
        val pcNonce = generateSequence { input.readLineUtf8() }.map(::parseMessage).firstOrNull { it?.first != "ping" }
            ?.takeIf { (type, _) -> type == "pairReveal" }
            ?.let { (_, body) -> runCatching { Base64.getDecoder().decode(body.decode<PairReveal>().nonce) }.getOrNull() }
            ?.takeIf { PairingCode.revealMatches(commit, it) }
            ?: return malformed(request, "no reveal matching the commit")
        return PendingPairing(request.pcId, request.pcName, PairingCode.compute(TlsIdentity.certificate.encoded, pcNonce, phoneNonce), request.handover)
    }

    suspend fun pair(socket: SSLSocket, input: InputStream, output: OutputStream, pending: PendingPairing): Boolean {
        val decision = CompletableDeferred<Decision>()
        if (System.currentTimeMillis() < pairingQuietUntil || !pairingDecision.compareAndSet(null, decision)) {
            Log.i(LOG_TAG, "Pairing with PC ${pending.pcId} ended: busy, another request is open or one ended less than ${PAIRING_QUIET_MILLIS / 1000} s ago")
            output.writeMessage(Rejected("busy"))
            return false
        }
        _pendingPairing.value = pending
        DuetNotifications.showPairing(context, pending)
        var outcome: Decision? = null
        try {
            outcome = coroutineScope {
                socket.soTimeout = PEER_POLL_MILLIS
                val peerWatch = launch {
                    while (true) {
                        ensureActive()
                        try {
                            if (input.read() == -1) break
                        } catch (idle: SocketTimeoutException) {
                            continue
                        }
                    }
                    decision.complete(Decision(false, "the PC closed the connection"))
                }
                withTimeoutOrNull(PAIRING_TIMEOUT_MILLIS) { decision.await() }.also { peerWatch.cancelAndJoin() }
            }
        } finally {
            if (outcome?.accepted != true) pairingQuietUntil = System.currentTimeMillis() + PAIRING_QUIET_MILLIS
            pairingDecision.set(null)
            if (_pendingPairing.compareAndSet(pending, null)) DuetNotifications.cancelPairing(context)
        }
        Log.i(LOG_TAG, "Pairing with PC ${pending.pcId} ended: ${outcome?.cause ?: "no answer on the phone within ${PAIRING_TIMEOUT_MILLIS / 1000} s"}")
        val accepted = outcome?.accepted
        when (accepted) {
            null -> output.writeMessage(Rejected("timeout"))
            false -> output.writeMessage(Rejected("declined"))
            true -> {
                val token = ByteArray(32).also(random::nextBytes)
                output.writeMessage(Paired(Base64.getEncoder().encodeToString(token)))
                trust.add(pending.pcId, pending.pcName, token)
            }
        }
        return accepted == true
    }

    private fun malformed(request: PairRequest, cause: String): PendingPairing? {
        Log.i(LOG_TAG, "Pairing with PC ${request.pcId} ended: rejected as malformed, $cause")
        return null
    }

    private class Decision(val accepted: Boolean, val cause: String)

    private companion object {
        const val PAIRING_TIMEOUT_MILLIS = 60_000L
        const val PAIRING_QUIET_MILLIS = 10_000L
        const val PEER_POLL_MILLIS = 500
    }
}
