package com.projectgraphite.duet.feature.calls

import kotlinx.serialization.Serializable

@Serializable
data class ContactsRequest(val request: Int, val query: String = "")

@Serializable
data class Contact(val name: String, val numbers: List<String>)

@Serializable
data class ContactList(val request: Int, val items: List<Contact>, val t: String = "contactList")

@Serializable
data class CallLogRequest(val request: Int, val before: Long? = null)

@Serializable
data class CallEntry(val number: String, val name: String, val type: String, val date: Long, val durationSec: Long)

@Serializable
data class CallLogList(val request: Int, val items: List<CallEntry>, val t: String = "callLogList")

@Serializable
data class PlaceCall(val number: String)

@Serializable
data class CallState(val state: String, val number: String, val name: String, val photo: String = "", val controls: Boolean = false, val silence: Boolean = false, val t: String = "callState")

@Serializable
data class CallMissed(val number: String, val name: String, val date: Long, val t: String = "callMissed")

@Serializable
data class CallResult(val action: String, val ok: Boolean, val error: String? = null, val t: String = "callResult")

@Serializable
data class CallError(val number: String, val error: String, val message: String? = null, val t: String = "callError")
