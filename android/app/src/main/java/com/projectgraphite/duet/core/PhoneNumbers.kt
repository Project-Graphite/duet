package com.projectgraphite.duet.core

import android.content.Context
import android.os.Build
import android.telephony.PhoneNumberUtils
import android.telephony.TelephonyManager

fun dialable(raw: String): String? = raw.filterNot { it in SEPARATORS }.takeIf { NUMBER.matches(it) }

fun Context.isEmergency(number: String): Boolean =
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) getSystemService(TelephonyManager::class.java).isEmergencyNumber(number) else @Suppress("DEPRECATION") PhoneNumberUtils.isEmergencyNumber(number)

class RateLimit(private val limit: Int, private val windowMillis: Long) {
    private val times = ArrayDeque<Long>()

    @Synchronized
    fun allow(now: Long): Boolean {
        while (times.isNotEmpty() && now - times.first() >= windowMillis) times.removeFirst()
        if (times.size >= limit) return false
        times.addLast(now)
        return true
    }

    @Synchronized
    fun reset() = times.clear()
}

const val EMERGENCY_REFUSAL = "Call emergency numbers from the phone"
private val NUMBER = Regex("^\\+?[0-9]{1,20}$")
private const val SEPARATORS = " -.()"