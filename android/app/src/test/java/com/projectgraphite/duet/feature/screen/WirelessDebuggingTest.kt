package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class WirelessDebuggingTest {
    private class FakeGlobalSettings(dev: Int, adb: Int, wifi: Int) : GlobalSettings {
        val values = mutableMapOf(
            WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED to dev,
            WirelessDebuggingController.ADB_ENABLED to adb,
            WirelessDebuggingController.ADB_WIFI_ENABLED to wifi,
        )
        val writes = mutableListOf<Pair<String, Int>>()

        override fun getInt(name: String, default: Int): Int = values[name] ?: default

        override fun putInt(name: String, value: Int): Boolean {
            writes += name to value
            values[name] = value
            return true
        }
    }

    private class MemorySnapshotStore : WirelessSnapshotStore {
        private var current: WirelessSnapshot? = null

        override fun load(): WirelessSnapshot? = current

        override fun save(snapshot: WirelessSnapshot) {
            current = snapshot
        }

        override fun clear() {
            current = null
        }
    }

    @Test
    fun remembersAndRestoresEveryCombinationOfTheThreeSettings() = runBlocking {
        for (dev in 0..1) {
            for (adb in 0..1) {
                for (wifi in 0..1) {
                    val settings = FakeGlobalSettings(dev, adb, wifi)
                    val store = MemorySnapshotStore()
                    val controller = WirelessDebuggingController(
                        settings, store, { true }, { true }, { AdbPortLookup.Found(37123) },
                    )
                    val result = controller.enable("pc-1", onWifi = true)
                    assertEquals("combo ($dev,$adb,$wifi)", WirelessResult.Ready(37123), result)
                    assertEquals(1, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, 0))
                    assertEquals(1, settings.getInt(WirelessDebuggingController.ADB_ENABLED, 0))
                    assertEquals(1, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, 0))
                    assertEquals(WirelessSnapshot(dev, adb, wifi), store.load())

                    controller.disable()
                    assertEquals("dev ($dev,$adb,$wifi)", dev, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
                    assertEquals("adb ($dev,$adb,$wifi)", adb, settings.getInt(WirelessDebuggingController.ADB_ENABLED, -1))
                    assertEquals("wifi ($dev,$adb,$wifi)", wifi, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, -1))
                    assertNull(store.load())
                }
            }
        }
    }

    @Test
    fun repeatedEnablePreservesOriginalSnapshot() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = WirelessDebuggingController(
            settings, store, { true }, { true }, { AdbPortLookup.Found(37123) },
        )
        assertEquals(WirelessResult.Ready(37123), controller.enable("pc-1", onWifi = true))
        assertEquals(WirelessResult.Ready(37123), controller.enable("pc-1", onWifi = true))
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())

        controller.disable()
        assertEquals(0, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, -1))
        assertNull(store.load())
    }

    @Test
    fun startupRestoresSettingsLeftChangedByAPreviousRun() = runBlocking {
        val settings = FakeGlobalSettings(0, 1, 0)
        val store = MemorySnapshotStore()
        val firstRun = WirelessDebuggingController(
            settings, store, { true }, { true }, { AdbPortLookup.Found(37123) },
        )
        assertEquals(WirelessResult.Ready(37123), firstRun.enable("pc-1", onWifi = true))
        assertEquals(1, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, 0))
        assertEquals(1, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, 0))

        val nextRun = WirelessDebuggingController(
            settings, store, { true }, { true }, { AdbPortLookup.Found(37123) },
        )
        nextRun.restoreIfNeeded()
        assertEquals(0, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertEquals(1, settings.getInt(WirelessDebuggingController.ADB_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, -1))
        assertNull(store.load())
    }

    @Test
    fun refusesWithoutGrantOrWifiOrSupportWithoutWritingSettings() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val noGrant = WirelessDebuggingController(settings, store, { false }, { true }, { AdbPortLookup.Found(37123) })
        assertEquals(WirelessResult.Failed("needs-extras"), noGrant.enable("pc-1", onWifi = true))

        val withGrant = WirelessDebuggingController(settings, store, { true }, { true }, { AdbPortLookup.Found(37123) })
        assertEquals(WirelessResult.Failed("needs-wifi"), withGrant.enable("pc-1", onWifi = false))

        val unsupported = WirelessDebuggingController(settings, store, { true }, { false }, { AdbPortLookup.Found(37123) })
        assertEquals(WirelessResult.Failed("unavailable"), unsupported.enable("pc-1", onWifi = true))

        assertTrue(settings.writes.isEmpty())
        assertNull(store.load())
    }

    @Test
    fun restoresImmediatelyWhenPortDiscoveryFails() = runBlocking {
        for ((lookup, expected) in listOf(AdbPortLookup.NotFound to "network-not-allowed", AdbPortLookup.Unavailable to "unavailable")) {
            val settings = FakeGlobalSettings(0, 0, 0)
            val store = MemorySnapshotStore()
            val controller = WirelessDebuggingController(settings, store, { true }, { true }, { lookup })
            assertEquals(WirelessResult.Failed(expected), controller.enable("pc-1", onWifi = true))
            assertEquals(0, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
            assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_ENABLED, -1))
            assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, -1))
            assertNull(store.load())
        }
    }

    @Test
    fun restoresAfterGraceWhenSessionEndsWithoutDisable() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = WirelessDebuggingController(
            settings, store, { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 60L,
        )
        assertEquals(WirelessResult.Ready(37123), controller.enable("pc-1", onWifi = true))
        controller.sessionEnded(this)
        assertEquals(1, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, 0))
        delay(140L)
        assertEquals(0, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, -1))
        assertNull(store.load())
    }

    @Test
    fun reEnablingDuringGraceKeepsOriginalSnapshotAndCancelsRestore() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = WirelessDebuggingController(
            settings, store, { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 80L,
        )
        assertEquals(WirelessResult.Ready(37123), controller.enable("pc-1", onWifi = true))
        controller.sessionEnded(this)
        delay(20L)
        assertEquals(WirelessResult.Ready(37123), controller.enable("pc-1", onWifi = true))
        delay(120L)
        assertEquals(1, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, 0))
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())

        controller.disable()
        assertEquals(0, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertNull(store.load())
    }

    @Test
    fun nonWifiReconnectOrDifferentPcOrIdleScreenRestoresImmediately() = runBlocking {
        val settings1 = FakeGlobalSettings(0, 0, 0)
        val store1 = MemorySnapshotStore()
        val c1 = WirelessDebuggingController(settings1, store1, { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 5_000L)
        c1.enable("pc-1", onWifi = true)
        c1.sessionConnected("pc-1", RouteKind.Bluetooth, this)
        assertEquals(0, settings1.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertNull(store1.load())

        val settings2 = FakeGlobalSettings(0, 0, 0)
        val store2 = MemorySnapshotStore()
        val c2 = WirelessDebuggingController(settings2, store2, { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 5_000L)
        c2.enable("pc-1", onWifi = true)
        c2.sessionConnected("pc-2", RouteKind.WiFi, this)
        assertEquals(0, settings2.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertNull(store2.load())

        val settings3 = FakeGlobalSettings(0, 0, 0)
        val store3 = MemorySnapshotStore()
        val c3 = WirelessDebuggingController(settings3, store3, { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 5_000L)
        c3.enable("pc-1", onWifi = true)
        c3.sessionEnded(this)
        c3.onScreenIdle()
        assertEquals(0, settings3.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertNull(store3.load())
    }

    @Test
    fun sameSessionReplacementStartsGraceSoAGonePcCannotLeaveItOn() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = WirelessDebuggingController(
            settings, store, { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 60L,
        )
        assertEquals(WirelessResult.Ready(37123), controller.enable("pc-1", onWifi = true))
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(1, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, 0))
        delay(140L)
        assertEquals(0, settings.getInt(WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_ENABLED, -1))
        assertEquals(0, settings.getInt(WirelessDebuggingController.ADB_WIFI_ENABLED, -1))
        assertNull(store.load())
    }

    @Test
    fun connectingWithNothingRememberedMakesNoWritesAndNoGrace() = runBlocking {
        val settings = FakeGlobalSettings(0, 1, 0)
        val controller = WirelessDebuggingController(
            settings, MemorySnapshotStore(), { true }, { true }, { AdbPortLookup.Found(37123) }, graceMillis = 30L,
        )
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        delay(80L)
        assertTrue(settings.writes.isEmpty())
    }

    @Test
    fun restoreWithoutSnapshotMakesNoWrites() {
        val settings = FakeGlobalSettings(0, 1, 0)
        val store = MemorySnapshotStore()
        val controller = WirelessDebuggingController(settings, store, { true }, { true }, { AdbPortLookup.Found(37123) })
        controller.restoreIfNeeded()
        assertTrue(settings.writes.isEmpty())
    }

    @Test
    fun unavailableReasonNamesWhichRequirementIsMissing() {
        assertNull(scrcpyUnavailableReason(onWifi = true, hasExtras = true))
        assertEquals("Needs Hands-free extras.", scrcpyUnavailableReason(onWifi = true, hasExtras = false))
        assertEquals("Needs Wi-Fi.", scrcpyUnavailableReason(onWifi = false, hasExtras = true))
        assertEquals("Needs Hands-free extras and Wi-Fi.", scrcpyUnavailableReason(onWifi = false, hasExtras = false))
    }
}
