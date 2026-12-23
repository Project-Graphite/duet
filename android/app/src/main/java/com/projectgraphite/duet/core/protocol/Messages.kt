@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.core.protocol

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.decodeFromJsonElement
import kotlinx.serialization.json.jsonObject
import java.util.UUID

const val PROTOCOL_VERSION = 1
const val DISCOVERY_PORT = 47820
const val SESSION_PORT = 47821
val BLUETOOTH_SESSION_UUID: UUID = UUID.fromString("6104c8e9-42e7-47b0-a275-6fc77d30f7b7")
val BLUETOOTH_TRANSFER_UUID: UUID = UUID.fromString("e9d451b0-46f1-4b20-a9a5-316f9f554f27")
const val MAX_LINE_BYTES = 1 shl 20
val VIDEO_FPS = 1..120
val VIDEO_BITRATES = 100_000..50_000_000

val DuetJson = Json {
    ignoreUnknownKeys = true
    encodeDefaults = true
}

fun parseMessage(line: String): Pair<String, JsonObject>? {
    val element = runCatching { DuetJson.parseToJsonElement(line).jsonObject }.getOrNull() ?: return null
    val type = (element["t"] as? JsonPrimitive)?.contentOrNull ?: return null
    return type to element
}

inline fun <reified T> JsonObject.decode(): T = DuetJson.decodeFromJsonElement(this)

@Serializable
data class Discover(val v: Int, val pcId: String, val pcName: String)

@Serializable
data class Announce(
    val id: String,
    val name: String,
    val model: String,
    val manufacturer: String,
    val port: Int,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val disconnected: Boolean = false,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val resume: Boolean = false,
    val v: Int = PROTOCOL_VERSION,
    val t: String = "announce",
)

@Serializable
data class PairRequest(val v: Int, val pcId: String, val pcName: String, val commit: String? = null, val handover: Boolean = false)

@Serializable
data class PairNonce(val nonce: String, val t: String = "pairNonce")

@Serializable
data class PairReveal(val nonce: String)

@Serializable
data class Hello(
    val v: Int, val pcId: String, val pcName: String, val token: String, val app: String = "", val resume: Boolean = false,
    val handover: Boolean = false, val session: String? = null, val received: Long = 0,
)

@Serializable
data class Credentials(val pcId: String, val token: String)

@Serializable
data class StreamPending(val reason: String, val t: String = "streamPending")

@Serializable
data class BitrateControl(val value: Int) {
    init {
        if (value !in VIDEO_BITRATES) throw SerializationException("bitrate out of range")
    }
}

@Serializable
data class Disconnect(val t: String = "disconnect")

@Serializable
data class Unpaired(val t: String = "unpaired")

@Serializable
data class Paired(val token: String, val t: String = "paired")

@Serializable
data class Rejected(val reason: String, val t: String = "rejected")

@Serializable
data class Welcome(
    val id: String,
    val name: String,
    val model: String,
    val manufacturer: String,
    val android: String,
    val sdk: Int,
    val app: String,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val session: String? = null,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val resumed: Boolean = false,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val received: Long = 0,
    val v: Int = PROTOCOL_VERSION,
    val t: String = "welcome",
)

@Serializable
data class Received(val count: Long, val t: String = "received")

@Serializable
data class Ending(val t: String = "ending")

@Serializable
data class Moving(val t: String = "moving")

@Serializable
data class Reachable(val host: String, val port: Int, val t: String = "reachable")

@Serializable
data class StreamOpening(val stream: String? = null, val rejoin: Boolean = false)

@Serializable
data class StreamEnd(val stream: String)

@Serializable
data class TransferOpening(val transfer: String? = null, val rejoin: Boolean = false, val from: Long = 0)

@Serializable
data class Continue(val received: Long, val t: String = "continue")

@Serializable
data class Pong(val t: String = "pong")

@Serializable
data class Saver(val on: Boolean, val t: String = "saver")

@Serializable
data class Pace(val relaxed: Boolean, val t: String = "pace")

@Serializable
enum class BluetoothState {
    @SerialName("ready") Ready,
    @SerialName("off") Off,
    @SerialName("denied") Denied,
    @SerialName("unsupported") Unsupported,
}

@Serializable
data class Bluetooth(val state: BluetoothState, val t: String = "bluetooth")
