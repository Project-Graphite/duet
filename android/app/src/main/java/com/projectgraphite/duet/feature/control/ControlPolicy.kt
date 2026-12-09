package com.projectgraphite.duet.feature.control

import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.toggle
import com.projectgraphite.duet.feature.clipboard.ClipboardMode

const val BANKING_SAFE = "phone.bankingSafe"
internal fun bankingSafeSetting(label: String) = toggle(BANKING_SAFE, label, Owner.Phone, true, phoneOnly = true)

data class ControlPolicy(val serviceOn: Boolean, val watchCopies: Boolean)

fun controlPolicy(bankingSafe: Boolean, inSession: Boolean, mode: ClipboardMode, secureSettings: Boolean, manuallyEnabled: Boolean): ControlPolicy {
    if (bankingSafe) return ControlPolicy(inSession && secureSettings, false)
    val serviceOn = manuallyEnabled || secureSettings && (inSession || mode.toPc)
    return ControlPolicy(serviceOn, serviceOn && mode.toPc)
}
