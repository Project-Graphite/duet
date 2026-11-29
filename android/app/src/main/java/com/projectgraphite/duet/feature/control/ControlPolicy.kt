package com.projectgraphite.duet.feature.control

import com.projectgraphite.duet.core.Owner
import com.projectgraphite.duet.core.toggle
import com.projectgraphite.duet.feature.clipboard.ClipboardMode

const val BANKING_SAFE = "phone.bankingSafe"
const val BANKING_CONTROL_HELP = "Set up Hands-free extras, or turn Safe for banking apps off."
internal val bankingSafeSetting = toggle(BANKING_SAFE, "Safe for banking apps", Owner.Phone, true, phoneOnly = true)

data class ControlPolicy(val serviceOn: Boolean, val watchCopies: Boolean)

fun controlPolicy(bankingSafe: Boolean, inSession: Boolean, mode: ClipboardMode, secureSettings: Boolean, manuallyEnabled: Boolean): ControlPolicy {
    if (bankingSafe) return ControlPolicy(inSession && secureSettings, false)
    val serviceOn = manuallyEnabled || secureSettings && (inSession || mode.toPc)
    return ControlPolicy(serviceOn, serviceOn && mode.toPc)
}
