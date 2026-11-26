package com.projectgraphite.duet.core

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.provider.Settings
import androidx.core.net.toUri

const val CONNECT_FIRST = "Connect to your PC first."

class HomeAction(val label: String, val unavailable: String? = null, val run: () -> Unit)

class Setting(val title: String, val detail: String, val preference: BooleanPreference)

class FeatureCard(
    val title: String,
    val status: String,
    val action: HomeAction? = null,
    val settings: List<Setting> = emptyList(),
    val trouble: Boolean = false,
)

class Waiting(val title: String, val detail: String, val action: HomeAction)

class Need(
    val title: String,
    val why: String,
    val permissions: List<String> = emptyList(),
    val optional: Boolean = false,
    val onFirstUse: Boolean = false,
    val wanted: Boolean = false,
    val label: String = "Open settings",
    val granted: (Context) -> Boolean = { context -> permissions.all { context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED } },
    val open: (Context) -> Intent = { context -> Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:${context.packageName}".toUri()) },
)

enum class ExtraState { On, Off, Reset }

class Extra(val title: String, val gives: String, val state: ExtraState, val note: String? = null, val action: HomeAction? = null)

class FeatureHome(
    val card: FeatureCard? = null,
    val waiting: Waiting? = null,
    val needs: List<Need> = emptyList(),
    val extras: List<Extra> = emptyList(),
)
