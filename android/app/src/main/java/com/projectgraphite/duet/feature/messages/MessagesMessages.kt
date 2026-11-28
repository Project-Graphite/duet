package com.projectgraphite.duet.feature.messages

import kotlinx.serialization.Serializable

@Serializable
data class SmsThreadsRequest(val request: Int)

@Serializable
data class SmsThread(val threadId: String, val address: String, val name: String, val snippet: String, val date: Long, val unread: Int)

@Serializable
data class SmsThreadList(val request: Int, val items: List<SmsThread>, val t: String = "smsThreadList")

@Serializable
data class SmsThreadRequest(val request: Int, val threadId: String, val cursor: String? = null)

@Serializable
data class MessagePart(val id: String, val mime: String)

@Serializable
data class SmsMessage(val id: String, val address: String, val body: String, val date: Long, val sent: Boolean, val parts: List<MessagePart> = emptyList())

@Serializable
data class SmsMessages(val request: Int, val threadId: String, val items: List<SmsMessage>, val next: String? = null, val error: String? = null, val t: String = "smsMessages")

@Serializable
data class SmsSend(val request: Int, val to: String, val text: String)

@Serializable
data class SmsResult(val request: Int, val ok: Boolean, val error: String? = null, val t: String = "smsResult")

@Serializable
data class SmsNew(val message: SmsMessage, val threadId: String, val name: String, val t: String = "smsNew")
