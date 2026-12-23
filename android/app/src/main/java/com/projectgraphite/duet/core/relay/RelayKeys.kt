package com.projectgraphite.duet.core.relay

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import java.io.IOException
import java.security.GeneralSecurityException
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.MessageDigest
import java.security.PrivateKey
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import java.util.Base64

internal class RelayKey(private val secret: PrivateKey, encoded: ByteArray) {
    val public: String = Base64.getEncoder().encodeToString(encoded)
    val device = MessageDigest.getInstance("SHA-256").digest(encoded).joinToString("") { "%02x".format(it) }

    fun prove(host: String, nonce: String, purpose: String, subject: String): String = try {
        Base64.getEncoder().encodeToString(
            Signature.getInstance("SHA256withECDSA").run {
                initSign(secret)
                update(listOf("duet-relay-1", host, nonce, purpose, subject).joinToString("\n").toByteArray())
                sign()
            },
        )
    } catch (failed: GeneralSecurityException) {
        throw IOException("The relay key could not sign", failed)
    }
}

internal object RelayKeys {
    private const val PREFIX = "duet-relay-"
    private const val PROVIDER = "AndroidKeyStore"

    private val keyStore: KeyStore by lazy { KeyStore.getInstance(PROVIDER).apply { load(null) } }

    @Synchronized
    fun of(peer: RelayPeer): RelayKey {
        val alias = PREFIX + peer.device
        if (!keyStore.containsAlias(alias)) generate(alias)
        return RelayKey(keyStore.getKey(alias, null) as PrivateKey, keyStore.getCertificate(alias).publicKey.encoded)
    }

    @Synchronized
    fun keepOnly(peers: Set<RelayPeer>) {
        val kept = peers.map { PREFIX + it.device }
        keyStore.aliases().toList().filter { it.startsWith(PREFIX) && it !in kept }.forEach(keyStore::deleteEntry)
    }

    private fun generate(alias: String) {
        KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, PROVIDER).run {
            initialize(
                KeyGenParameterSpec.Builder(alias, KeyProperties.PURPOSE_SIGN)
                    .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
                    .setDigests(KeyProperties.DIGEST_SHA256)
                    .build(),
            )
            generateKeyPair()
        }
    }
}
