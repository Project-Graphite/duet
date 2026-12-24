package com.projectgraphite.duet.feature.apps

import com.projectgraphite.duet.core.protocol.DuetJson
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.protocol.parseMessage
import org.junit.Assert.assertEquals
import org.junit.Test
import java.util.Locale

class AppsMessagesTest {
    @Test
    fun appsAreSortedByTheLocaleWithOneEntryForEachPackage() {
        val apps = listOf(
            InstalledApp("org.zebra", "zebra"),
            InstalledApp("org.eclair", "Éclair"),
            InstalledApp("org.apple", "Apple"),
            InstalledApp("org.apple", "Apple settings"),
            InstalledApp("org.fig", "fig"),
        )
        assertEquals(listOf("Apple", "Éclair", "fig", "zebra"), sortedApps(apps, Locale.US).map { it.label })
    }

    @Test
    fun theListStaysWithinOneLine() {
        val apps = (0..MAX_APPS).map { InstalledApp("org.app$it", "App $it") }
        assertEquals(MAX_APPS, sortedApps(apps, Locale.US).size)
    }

    @Test
    fun linesKeepTheirWireShape() {
        assertEquals("""{"t":"appsChanged"}""", DuetJson.encodeToString(AppsChanged()))
        assertEquals(
            """{"request":3,"sdk":36,"apps":[{"package":"org.mail","label":"Mail"}],"t":"appListResult"}""",
            DuetJson.encodeToString(AppListResult(3, 36, listOf(InstalledApp("org.mail", "Mail")))),
        )
        assertEquals("""{"request":4,"icons":{"org.mail":"AAAA"},"t":"appIconsResult"}""", DuetJson.encodeToString(AppIconsResult(4, mapOf("org.mail" to "AAAA"))))
        assertEquals(AppListRequest(3), parseMessage("""{"t":"appList","request":3}""")!!.second.decode<AppListRequest>())
        assertEquals(AppIconsRequest(4, listOf("org.mail")), parseMessage("""{"t":"appIcons","request":4,"packages":["org.mail"]}""")!!.second.decode<AppIconsRequest>())
    }
}
