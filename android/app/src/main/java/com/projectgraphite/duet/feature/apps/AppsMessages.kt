package com.projectgraphite.duet.feature.apps

import kotlinx.serialization.Serializable
import java.text.Collator
import java.util.Locale

@Serializable
data class AppsChanged(val t: String = "appsChanged")

@Serializable
data class AppListRequest(val request: Int)

@Serializable
data class InstalledApp(val `package`: String, val label: String)

@Serializable
data class AppListResult(val request: Int, val sdk: Int, val apps: List<InstalledApp>, val t: String = "appListResult")

@Serializable
data class AppIconsRequest(val request: Int, val packages: List<String>)

@Serializable
data class AppIconsResult(val request: Int, val icons: Map<String, String>, val t: String = "appIconsResult")

fun sortedApps(apps: List<InstalledApp>, locale: Locale): List<InstalledApp> {
    val collator = Collator.getInstance(locale)
    return apps.distinctBy { it.`package` }.sortedWith { first, second -> collator.compare(first.label, second.label) }.take(MAX_APPS)
}

const val MAX_APPS = 2_000
const val MAX_APP_LABEL = 100
const val MAX_ICONS = 12
