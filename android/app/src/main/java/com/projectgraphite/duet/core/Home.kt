package com.projectgraphite.duet.core

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.provider.Settings
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.core.net.toUri

class HomeAction(val label: String, val unavailable: String? = null, val done: String? = null, val run: () -> Unit)

enum class Tone { Calm, Live, Waiting, Trouble }

class FeatureCard(
    val title: String,
    val state: String,
    val tone: Tone = Tone.Calm,
    val actions: List<HomeAction> = emptyList(),
    val detail: String? = null,
)

class Waiting(val title: String, val action: HomeAction)

class Need(
    val title: String,
    val why: String,
    val permissions: List<String> = emptyList(),
    val optional: Boolean = false,
    val onFirstUse: Boolean = false,
    val wanted: Boolean = false,
    val label: String? = null,
    val granted: (Context) -> Boolean = { context -> permissions.all { context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED } },
    val open: (Context) -> Intent = { context -> Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:${context.packageName}".toUri()) },
)

enum class ExtraState { On, Off, Reset }

class Extra(val title: String, val state: ExtraState, val detail: String, val action: HomeAction? = null)

class LocalToggle(val label: String, val detail: String, val preference: BooleanPreference)

const val SHARING = "sharing"
const val ABOUT = "about"

class PageNavigation(val argument: String?, val open: (String) -> Unit, val back: (() -> Unit)?)

class Module(val id: String, val title: String)

class Page(
    val id: String,
    val title: String,
    val icon: ImageVector,
    val badge: Int = 0,
    val watching: (Boolean) -> Unit = { },
    val listed: Boolean = true,
    val screen: @Composable (PageNavigation) -> Unit,
)

class Quick(val label: String, val description: String, val icon: ImageVector, val on: Boolean = false, val unavailable: String? = null, val done: String? = null, val run: () -> Unit)

class FeatureHome(
    val card: FeatureCard? = null,
    val waiting: Waiting? = null,
    val needs: List<Need> = emptyList(),
    val extras: List<Extra> = emptyList(),
    val pages: List<Page> = emptyList(),
    val toggles: List<LocalToggle> = emptyList(),
    val quick: List<Quick> = emptyList(),
    val switches: List<Quick> = emptyList(),
)
