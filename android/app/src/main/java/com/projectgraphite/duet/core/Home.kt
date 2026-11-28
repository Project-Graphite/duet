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
    val label: String = "Open settings",
    val granted: (Context) -> Boolean = { context -> permissions.all { context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED } },
    val open: (Context) -> Intent = { context -> Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:${context.packageName}".toUri()) },
)

enum class ExtraState { On, Off, Reset }

class Extra(val title: String, val state: ExtraState, val detail: String, val action: HomeAction? = null)

class LocalToggle(val label: String, val preference: BooleanPreference)

sealed interface Block

class Item(
    val title: String,
    val value: String? = null,
    val detail: String? = null,
    val tone: Tone = Tone.Calm,
) : Block

class Note(val text: String) : Block

class PageNavigation(val argument: String?, val open: (String) -> Unit, val back: (() -> Unit)?)

class Module(val id: String, val title: String, val icon: ImageVector)

class Page(
    val id: String,
    val title: String,
    val entry: String,
    val icon: ImageVector,
    val blocks: List<Block> = emptyList(),
    val badge: Int = 0,
    val screen: (@Composable (PageNavigation) -> Unit)? = null,
    val watching: (Boolean) -> Unit = { },
)

enum class QuickState { Off, On, Busy }

class Quick(val label: String, val icon: ImageVector, val state: QuickState = QuickState.Off, val unavailable: String? = null, val run: () -> Unit)

class DashWidget(val id: String, val title: String, val wide: Boolean, val content: @Composable (open: (String) -> Unit) -> Unit)

class Extension(val title: String, val warning: String, val toggles: List<LocalToggle>)

class FeatureHome(
    val card: FeatureCard? = null,
    val waiting: Waiting? = null,
    val needs: List<Need> = emptyList(),
    val extras: List<Extra> = emptyList(),
    val pages: List<Page> = emptyList(),
    val extension: Extension? = null,
    val quick: List<Quick> = emptyList(),
    val widgets: List<DashWidget> = emptyList(),
)
