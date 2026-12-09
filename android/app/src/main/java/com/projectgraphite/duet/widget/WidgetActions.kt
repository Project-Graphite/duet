package com.projectgraphite.duet.widget

import android.content.Context
import android.content.Intent
import androidx.glance.GlanceId
import androidx.glance.action.Action
import androidx.glance.action.ActionParameters
import androidx.glance.action.actionParametersOf
import androidx.glance.appwidget.action.ActionCallback
import androidx.glance.appwidget.action.actionRunCallback
import androidx.glance.action.actionStartActivity
import androidx.glance.appwidget.action.actionStartActivity as actionStartIntent
import com.projectgraphite.duet.core.toggleConnection
import com.projectgraphite.duet.feature
import com.projectgraphite.duet.feature.pcremote.PcRemoteFeature
import com.projectgraphite.duet.link
import com.projectgraphite.duet.ui.MainActivity

private val KEY = ActionParameters.Key<String>("key")

internal fun openApp() = actionStartActivity<MainActivity>()

internal fun pcMediaKey(key: String): Action = actionRunCallback<PressPcMediaKey>(actionParametersOf(KEY to key))

internal fun quickAction(context: Context, action: WidgetAction): Action =
    action.activity?.let { actionStartIntent(Intent(context, it).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
        ?: actionRunCallback<RunQuickAction>(actionParametersOf(KEY to action.id))

internal fun toggleConnection(): Action = actionRunCallback<ToggleConnection>()

class PressPcMediaKey : ActionCallback {
    override suspend fun onAction(context: Context, glanceId: GlanceId, parameters: ActionParameters) {
        context.feature<PcRemoteFeature>().press(checkNotNull(parameters[KEY]))
    }
}

class RunQuickAction : ActionCallback {
    override suspend fun onAction(context: Context, glanceId: GlanceId, parameters: ActionParameters) {
        val link = context.link
        link.features.filter(link::included).flatMap { it.quickActions }.first { it.id == checkNotNull(parameters[KEY]) }.open(context).send()
    }
}

class ToggleConnection : ActionCallback {
    override suspend fun onAction(context: Context, glanceId: GlanceId, parameters: ActionParameters) = context.link.toggleConnection()
}
