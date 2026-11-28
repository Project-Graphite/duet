package com.projectgraphite.duet.feature.messages

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import com.projectgraphite.duet.feature

class SmsReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) = context.feature<MessagesFeature>().received(intent)
}
