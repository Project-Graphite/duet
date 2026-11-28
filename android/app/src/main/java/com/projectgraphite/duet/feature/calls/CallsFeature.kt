package com.projectgraphite.duet.feature.calls

import android.Manifest
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Bundle
import android.provider.CallLog
import android.provider.ContactsContract
import android.telecom.TelecomManager
import android.telephony.TelephonyManager
import android.util.Log
import androidx.core.content.ContextCompat
import com.projectgraphite.duet.core.EMERGENCY_REFUSAL
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.dialable
import com.projectgraphite.duet.core.isEmergency
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LOG_TAG
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject

class CallsFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val resolver = context.contentResolver
    private val telecom = context.getSystemService(TelecomManager::class.java)
    private val access = MutableStateFlow(allowed(Manifest.permission.READ_CALL_LOG))
    private val asked = MutableStateFlow(false)
    @Volatile private var scope: CoroutineScope? = null
    @Volatile private var lastState = "idle"

    override val module = Module("calls", "Calls", DuetIcons.call)
    override val messageTypes = setOf("contacts", "callLog", "call", "callAnswer", "callEnd")

    private val phoneState = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            val state = when (intent.getStringExtra(TelephonyManager.EXTRA_STATE)) {
                TelephonyManager.EXTRA_STATE_RINGING -> "ringing"
                TelephonyManager.EXTRA_STATE_OFFHOOK -> "active"
                else -> "idle"
            }
            @Suppress("DEPRECATION")
            val number = intent.getStringExtra(TelephonyManager.EXTRA_INCOMING_NUMBER).orEmpty().take(MAX_TEXT)
            if (state != "idle" && number.isEmpty() || state == "idle" && lastState == "idle") return
            lastState = state
            scope?.launch { host.post(CallState(state, number, nameOf(number))) }
        }
    }

    override fun start(scope: CoroutineScope) {
        this.scope = scope
        ContextCompat.registerReceiver(context, phoneState, IntentFilter(TelephonyManager.ACTION_PHONE_STATE_CHANGED), ContextCompat.RECEIVER_EXPORTED)
    }

    override fun stop() {
        context.unregisterReceiver(phoneState)
        scope = null
    }

    override fun refresh() {
        access.value = allowed(Manifest.permission.READ_CALL_LOG)
    }

    override fun receive(type: String, body: JsonObject) {
        val linkScope = scope ?: return
        if (CALL_PERMISSIONS.any { !allowed(it) }) asked.value = true
        when (type) {
            "contacts" -> {
                val request = body.decode<ContactsRequest>()
                linkScope.launch { host.post(ContactList(request.request, if (allowed(Manifest.permission.READ_CONTACTS)) contacts(request.query.take(MAX_TEXT)) else emptyList())) }
            }
            "callLog" -> {
                val request = body.decode<CallLogRequest>()
                linkScope.launch { host.post(CallLogList(request.request, if (allowed(Manifest.permission.READ_CALL_LOG)) calls(request.before) else emptyList())) }
            }
            "call" -> {
                val raw = body.decode<PlaceCall>().number.take(MAX_TEXT)
                val number = dialable(raw)
                val error = when {
                    number == null -> "invalid"
                    context.isEmergency(number) -> "emergency"
                    !allowed(Manifest.permission.CALL_PHONE) -> "no-access"
                    else -> null
                }
                if (error != null) host.post(CallError(raw, error, if (error == "emergency") EMERGENCY_REFUSAL else null)) else telecom.placeCall(Uri.fromParts("tel", number, null), Bundle())
            }
            "callAnswer" -> if (allowed(Manifest.permission.ANSWER_PHONE_CALLS)) @Suppress("DEPRECATION") telecom.acceptRingingCall()
            "callEnd" -> if (allowed(Manifest.permission.ANSWER_PHONE_CALLS)) {
                @Suppress("DEPRECATION")
                val ended = telecom.endCall()
                if (!ended) Log.i(LOG_TAG, "Android did not end the call")
            }
        }
    }

    override val home: Flow<FeatureHome> = combine(host.status, access, asked) { link, allowed, wanted ->
        FeatureHome(
            card = FeatureCard(
                "Calls",
                when {
                    !allowed -> "Needs access"
                    link.state != LinkState.Connected -> "Not connected"
                    else -> "Shared with your PC"
                },
                if (allowed && link.state == LinkState.Connected) Tone.Live else Tone.Calm,
                detail = "Your PC shows calls, your call history and contacts, and can start, answer and end calls on this phone. The call's sound stays on the phone.",
            ),
            needs = listOf(Need("Calls", "Lets your PC show your calls and contacts and start, answer and end calls.", CALL_PERMISSIONS, onFirstUse = true, wanted = wanted && !allowed)),
        )
    }

    private fun allowed(permission: String) = context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    private fun contacts(query: String): List<Contact> {
        val numbers = LinkedHashMap<String, MutableList<String>>()
        resolver.query(
            ContactsContract.CommonDataKinds.Phone.CONTENT_URI,
            arrayOf(ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME, ContactsContract.CommonDataKinds.Phone.NUMBER),
            if (query.isBlank()) null else "${ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME} LIKE ? OR ${ContactsContract.CommonDataKinds.Phone.NUMBER} LIKE ?",
            if (query.isBlank()) null else arrayOf("%$query%", "%$query%"),
            "${ContactsContract.CommonDataKinds.Phone.DISPLAY_NAME} ASC",
        )?.use { cursor ->
            while (cursor.moveToNext()) {
                val name = cursor.getString(0).orEmpty().take(MAX_TEXT)
                if (name !in numbers && numbers.size >= MAX_CONTACTS) break
                numbers.getOrPut(name) { mutableListOf() }.takeIf { it.size < MAX_NUMBERS }?.add(cursor.getString(1).orEmpty().take(MAX_TEXT))
            }
        }
        return numbers.map { (name, list) -> Contact(name, list.distinct()) }
    }

    private fun calls(before: Long?): List<CallEntry> =
        resolver.query(
            CallLog.Calls.CONTENT_URI,
            arrayOf(CallLog.Calls.NUMBER, CallLog.Calls.CACHED_NAME, CallLog.Calls.TYPE, CallLog.Calls.DATE, CallLog.Calls.DURATION),
            "${CallLog.Calls.DATE} < ?",
            arrayOf((before ?: Long.MAX_VALUE).toString()),
            "${CallLog.Calls.DATE} DESC",
        )?.use { cursor ->
            generateSequence { if (cursor.moveToNext()) cursor else null }.take(MAX_CALLS).map {
                CallEntry(
                    it.getString(0).orEmpty().take(MAX_TEXT),
                    it.getString(1).orEmpty().take(MAX_TEXT),
                    when (it.getInt(2)) {
                        CallLog.Calls.INCOMING_TYPE -> "incoming"
                        CallLog.Calls.OUTGOING_TYPE -> "outgoing"
                        CallLog.Calls.MISSED_TYPE -> "missed"
                        else -> "rejected"
                    },
                    it.getLong(3),
                    it.getLong(4),
                )
            }.toList()
        }.orEmpty()

    private fun nameOf(number: String): String {
        if (number.isBlank() || !allowed(Manifest.permission.READ_CONTACTS)) return ""
        val uri = Uri.withAppendedPath(ContactsContract.PhoneLookup.CONTENT_FILTER_URI, Uri.encode(number))
        return resolver.query(uri, arrayOf(ContactsContract.PhoneLookup.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null }.orEmpty().take(MAX_TEXT)
    }

    private companion object {
        val CALL_PERMISSIONS = listOf(
            Manifest.permission.READ_PHONE_STATE, Manifest.permission.READ_CALL_LOG, Manifest.permission.CALL_PHONE,
            Manifest.permission.ANSWER_PHONE_CALLS, Manifest.permission.READ_CONTACTS,
        )
        const val MAX_TEXT = 80
        const val MAX_CONTACTS = 50
        const val MAX_NUMBERS = 5
        const val MAX_CALLS = 50
    }
}
