@file:OptIn(ExperimentalSerializationApi::class)

package com.projectgraphite.duet.protocol

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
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
data class PairRequest(val v: Int, val pcId: String, val pcName: String, val commit: String? = null)

@Serializable
data class PairNonce(val nonce: String, val t: String = "pairNonce")

@Serializable
data class PairReveal(val nonce: String)

@Serializable
data class Hello(val v: Int, val pcId: String, val pcName: String, val token: String, val app: String = "", val resume: Boolean = false)

@Serializable
data class Disconnect(val t: String = "disconnect")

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
    val v: Int = PROTOCOL_VERSION,
    val t: String = "welcome",
)

@Serializable
data class Pong(val t: String = "pong")

@Serializable
data class Battery(val level: Int, val charging: Boolean, val t: String = "battery")

@Serializable
data class AdbState(
    val wirelessDebugging: Boolean,
    val canEnable: Boolean,
    val tlsPort: Int?,
    val pairingPort: Int?,
    @EncodeDefault(EncodeDefault.Mode.NEVER) val developerOptions: Boolean = false,
    val t: String = "adb",
)

@Serializable
enum class BluetoothState {
    @SerialName("ready") Ready,
    @SerialName("off") Off,
    @SerialName("denied") Denied,
    @SerialName("unsupported") Unsupported,
}

@Serializable
data class Bluetooth(val state: BluetoothState, val t: String = "bluetooth")

@Serializable
data class RingState(val ringing: Boolean, val t: String = "ringState")

@Serializable
data class NotificationPosted(
    val key: String,
    @SerialName("package") val packageName: String,
    val app: String,
    val title: String,
    val text: String,
    val time: Long,
    val t: String = "notification",
)

@Serializable
data class NotificationRemoved(val key: String, val t: String = "notificationRemoved")

@Serializable
data class Clipboard(val text: String, val t: String = "clipboard")

@Serializable
data class StreamRequest(val mode: String, val t: String = "streamRequest")

@Serializable
data class StreamState(val mode: String, val error: String? = null, val via: String? = null)

@Serializable
data class FileOffer(val id: String, val name: String, val size: Long, val mime: String, val t: String = "fileOffer")

@Serializable
data class FileGet(val pcId: String, val token: String, val id: String)

@Serializable
data class FilePut(val pcId: String, val token: String, val name: String, val size: Long, val mime: String = "application/octet-stream")

@Serializable
data class FileSaved(val name: String, val t: String = "fileSaved")
