package com.projectgraphite.duet.feature.screen

import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.RouteKind
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.async
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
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
        var failWrites = false

        override fun getInt(name: String, default: Int): Int = values[name] ?: default

        override fun putInt(name: String, value: Int): Boolean {
            if (failWrites) return false
            writes += name to value
            values[name] = value
            return true
        }
    }

    private class MemorySnapshotStore : WirelessSnapshotStore {
        private var current: WirelessSnapshot? = null
        var failSave = false

        override fun load(): WirelessSnapshot? = current

        override fun save(snapshot: WirelessSnapshot): Boolean {
            if (failSave) return false
            current = snapshot
            return true
        }

        override fun clear() {
            current = null
        }
    }

    private val dev = WirelessDebuggingController.DEVELOPMENT_SETTINGS_ENABLED
    private val adb = WirelessDebuggingController.ADB_ENABLED
    private val wifi = WirelessDebuggingController.ADB_WIFI_ENABLED

    private fun controller(
        settings: GlobalSettings,
        store: WirelessSnapshotStore,
        grant: () -> Boolean = { true },
        supported: () -> Boolean = { true },
        graceMillis: Long = 60_000L,
        lateApprovalMillis: Long = 150L,
        pollMillis: Long = 20L,
        lookup: suspend () -> AdbPortLookup = { AdbPortLookup.Found(37123) },
    ) = WirelessDebuggingController(settings, store, grant, supported, lookup, graceMillis, lateApprovalMillis, pollMillis)

    private suspend fun CoroutineScope.mirror(controller: WirelessDebuggingController, pc: String = "pc-1", connect: Boolean = true): WirelessResult {
        if (connect) controller.sessionConnected(pc, RouteKind.WiFi, this)
        return controller.enable("mirror", pc, controller.currentEpoch, true, this)
    }

    @Test
    fun remembersAndRestoresEveryCombinationOfTheThreeSettings() = runBlocking {
        for (d in 0..1) {
            for (a in 0..1) {
                for (w in 0..1) {
                    val settings = FakeGlobalSettings(d, a, w)
                    val store = MemorySnapshotStore()
                    val controller = controller(settings, store)
                    assertEquals("combo ($d,$a,$w)", WirelessResult.Ready(37123), mirror(controller))
                    assertEquals(1, settings.getInt(dev, 0))
                    assertEquals(1, settings.getInt(adb, 0))
                    assertEquals(1, settings.getInt(wifi, 0))
                    assertEquals(WirelessSnapshot(d, a, w), store.load())

                    controller.release("mirror")
                    assertEquals("dev ($d,$a,$w)", d, settings.getInt(dev, -1))
                    assertEquals("adb ($d,$a,$w)", a, settings.getInt(adb, -1))
                    assertEquals("wifi ($d,$a,$w)", w, settings.getInt(wifi, -1))
                    assertNull(store.load())
                }
            }
        }
    }

    @Test
    fun repeatedEnablePreservesOriginalSnapshot() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        assertEquals(WirelessResult.Ready(37123), mirror(controller, connect = false))
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())

        controller.release("mirror")
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun startupRestoresSettingsLeftChangedByAPreviousRun() = runBlocking {
        val settings = FakeGlobalSettings(0, 1, 0)
        val store = MemorySnapshotStore()
        assertEquals(WirelessResult.Ready(37123), mirror(controller(settings, store)))
        assertEquals(1, settings.getInt(dev, 0))
        assertEquals(1, settings.getInt(wifi, 0))

        controller(settings, store).restoreIfNeeded()
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(1, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun refusesWithoutGrantOrWifiOrSupportWithoutWritingSettings() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val noGrant = controller(settings, store, grant = { false })
        noGrant.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Failed("needs-extras"), noGrant.enable("mirror", "pc-1", noGrant.currentEpoch, true, this))

        val withGrant = controller(settings, store)
        withGrant.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Failed("needs-wifi"), withGrant.enable("mirror", "pc-1", withGrant.currentEpoch, false, this))

        val unsupported = controller(settings, store, supported = { false })
        unsupported.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Failed("unavailable"), unsupported.enable("mirror", "pc-1", unsupported.currentEpoch, true, this))

        assertTrue(settings.writes.isEmpty())
        assertNull(store.load())
    }

    @Test
    fun unavailablePortLookupRestoresAndClearsTheRecord() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, lookup = { AdbPortLookup.Unavailable })
        assertEquals(WirelessResult.Failed("unavailable"), mirror(controller))
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun aFailedDurableSaveChangesNothing() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore().apply { failSave = true }
        assertEquals(WirelessResult.Failed("unavailable"), mirror(controller(settings, store)))
        assertTrue(settings.writes.isEmpty())
        assertNull(store.load())
    }

    @Test
    fun theRecordSurvivesARevokedGrantAndAFailedWriteUntilEverythingIsRestored() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        var granted = true
        val controller = controller(settings, store, grant = { granted })
        assertEquals(WirelessResult.Ready(37123), mirror(controller))

        granted = false
        controller.release("mirror")
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())
        assertEquals(1, settings.getInt(wifi, 0))

        granted = true
        settings.failWrites = true
        controller.restoreIfNeeded()
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())

        settings.failWrites = false
        controller.restoreIfNeeded()
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun restoresAfterGraceWhenSessionEndsWithoutOff() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, graceMillis = 60L)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        controller.sessionEnded(this)
        assertEquals(1, settings.getInt(dev, 0))
        delay(140L)
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun reEnablingDuringGraceKeepsOriginalSnapshotAndCancelsRestore() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, graceMillis = 80L)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        controller.sessionEnded(this)
        delay(20L)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        delay(120L)
        assertEquals(1, settings.getInt(dev, 0))
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())

        controller.release("mirror")
        assertEquals(0, settings.getInt(dev, -1))
        assertNull(store.load())
    }

    @Test
    fun nonWifiReconnectOrDifferentPcOrIdleScreenRestoresImmediately() = runBlocking {
        val settings1 = FakeGlobalSettings(0, 0, 0)
        val store1 = MemorySnapshotStore()
        val c1 = controller(settings1, store1, graceMillis = 5_000L)
        mirror(c1)
        c1.sessionConnected("pc-1", RouteKind.Bluetooth, this)
        assertEquals(0, settings1.getInt(dev, -1))
        assertNull(store1.load())

        val settings2 = FakeGlobalSettings(0, 0, 0)
        val store2 = MemorySnapshotStore()
        val c2 = controller(settings2, store2, graceMillis = 5_000L)
        mirror(c2)
        c2.sessionConnected("pc-2", RouteKind.WiFi, this)
        assertEquals(0, settings2.getInt(dev, -1))
        assertNull(store2.load())

        val settings3 = FakeGlobalSettings(0, 0, 0)
        val store3 = MemorySnapshotStore()
        val c3 = controller(settings3, store3, graceMillis = 5_000L)
        mirror(c3)
        c3.sessionEnded(this)
        c3.onScreenIdle()
        assertEquals(0, settings3.getInt(dev, -1))
        assertNull(store3.load())
    }

    @Test
    fun sameSessionReplacementStartsGraceSoAGonePcCannotLeaveItOn() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, graceMillis = 60L)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(1, settings.getInt(dev, 0))
        delay(140L)
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun connectingWithNothingRememberedMakesNoWritesAndNoGrace() = runBlocking {
        val settings = FakeGlobalSettings(0, 1, 0)
        val controller = controller(settings, MemorySnapshotStore(), graceMillis = 30L)
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        delay(80L)
        assertTrue(settings.writes.isEmpty())
    }

    @Test
    fun wirelessDebuggingLeftOnByAnOlderVersionIsSwitchedOffAndNothingElse() {
        val settings = FakeGlobalSettings(1, 1, 1)
        val store = MemorySnapshotStore()
        controller(settings, store).restoreWifiLeftOnBeforeSnapshots()
        assertEquals(1, settings.getInt(dev, -1))
        assertEquals(1, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun restoreWithoutSnapshotMakesNoWrites() {
        val settings = FakeGlobalSettings(0, 1, 0)
        controller(settings, MemorySnapshotStore()).restoreIfNeeded()
        assertTrue(settings.writes.isEmpty())
    }

    @Test
    fun aCommandFromAReplacedSessionDoesNothing() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store)
        controller.sessionConnected("pc-a", RouteKind.WiFi, this)
        val staleEpoch = controller.currentEpoch
        controller.sessionConnected("pc-b", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Failed("unavailable"), controller.enable("mirror", "pc-a", staleEpoch, true, this))
        assertTrue(settings.writes.isEmpty())
        assertNull(store.load())
        assertTrue(!controller.isCurrent(staleEpoch))
    }

    @Test
    fun aSessionReplacedWhileTheLookupRunsRestoresAndAnswersNothingForTheOldPc() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val lookup = CompletableDeferred<AdbPortLookup>()
        val controller = controller(settings, store, lookup = { lookup.await() })
        controller.sessionConnected("pc-a", RouteKind.WiFi, this)
        val staleEpoch = controller.currentEpoch
        val result = async { controller.enable("mirror", "pc-a", staleEpoch, true, this@runBlocking) }
        delay(30L)
        assertEquals(1, settings.getInt(wifi, 0))
        controller.sessionConnected("pc-b", RouteKind.WiFi, this)
        lookup.complete(AdbPortLookup.Found(37123))
        assertEquals(WirelessResult.Failed("unavailable"), result.await())
        assertTrue(!controller.isCurrent(staleEpoch))
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun aLateApprovalOfTheNetworkDialogIsUndoneAndTheRecordIsKeptUntilThen() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, lookup = { AdbPortLookup.NotFound })
        assertEquals(WirelessResult.Failed("network-not-allowed"), mirror(controller))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNotNull(store.load())

        settings.values[wifi] = 1
        settings.values[adb] = 1
        settings.values[dev] = 1
        delay(60L)
        assertEquals(0, settings.getInt(wifi, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(dev, -1))
        delay(200L)
        assertNull(store.load())
    }

    @Test
    fun approvingTheNetworkYourselfIsNotUndoneWhileThePortIsNotFound() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, lateApprovalMillis = 1_000L, pollMillis = 50L, lookup = { AdbPortLookup.NotFound })
        assertEquals(WirelessResult.Failed("network-not-allowed"), mirror(controller))
        controller.approveNetwork(this)

        settings.values[wifi] = 1
        settings.values[adb] = 1
        settings.values[dev] = 1
        delay(300L)
        assertEquals(1, settings.getInt(wifi, -1))
        assertEquals(1, settings.getInt(adb, -1))
        assertEquals(1, settings.getInt(dev, -1))
        assertNotNull(store.load())
        controller.restoreIfNeeded()
    }

    @Test
    fun onceThePortIsFoundTheNetworkIsApprovedAndTheSettingsAreRestored() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        var lookup: AdbPortLookup = AdbPortLookup.NotFound
        val controller = controller(settings, store, lateApprovalMillis = 1_000L, pollMillis = 50L, lookup = { lookup })
        assertEquals(WirelessResult.Failed("network-not-allowed"), mirror(controller))
        controller.approveNetwork(this)
        settings.values[wifi] = 1
        settings.values[adb] = 1
        settings.values[dev] = 1
        delay(150L)
        assertEquals(1, settings.getInt(wifi, -1))

        lookup = AdbPortLookup.Found(37123)
        delay(200L)
        assertEquals(0, settings.getInt(wifi, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(dev, -1))
        assertNull(store.load())
    }

    @Test
    fun anApprovalThatNeverHappensEndsWithTheSettingsRestoredAtTheEndOfTheWindow() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, lateApprovalMillis = 300L, pollMillis = 50L, lookup = { AdbPortLookup.NotFound })
        assertEquals(WirelessResult.Failed("network-not-allowed"), mirror(controller))
        controller.approveNetwork(this)
        settings.values[wifi] = 1
        settings.values[dev] = 1
        delay(150L)
        assertEquals(1, settings.getInt(wifi, -1))
        assertNotNull(store.load())

        delay(300L)
        assertEquals(0, settings.getInt(wifi, -1))
        assertEquals(0, settings.getInt(dev, -1))
        assertNull(store.load())
    }

    @Test
    fun approvingTheNetworkWithNothingToApproveDoesNothing() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val controller = controller(settings, MemorySnapshotStore())
        controller.approveNetwork(this)
        assertTrue(settings.writes.isEmpty())
    }

    @Test
    fun aRecordKeptForALateApprovalIsRestoredAtStartup() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        assertEquals(WirelessResult.Failed("network-not-allowed"), mirror(controller(settings, store, lookup = { AdbPortLookup.NotFound })))
        settings.values[wifi] = 1
        settings.values[dev] = 1
        controller(settings, store).restoreIfNeeded()
        assertEquals(0, settings.getInt(wifi, -1))
        assertEquals(0, settings.getInt(dev, -1))
        assertNull(store.load())
    }

    @Test
    fun developerOptionsSwitchedOffByTheUserStayOff() = runBlocking {
        val settings = FakeGlobalSettings(1, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        settings.values[dev] = 0
        settings.values[wifi] = 0
        controller.release("mirror")
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertNull(store.load())
    }

    @Test
    fun migrationAndMirrorShareOneRecordOfTheOriginalSettings() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store)
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Ready(37123), controller.enable("migration", "pc-1", controller.currentEpoch, true, this))
        assertEquals(WirelessResult.Ready(37123), controller.enable("mirror", "pc-1", controller.currentEpoch, true, this))
        assertEquals(WirelessSnapshot(0, 0, 0), store.load())

        controller.release("migration")
        assertEquals(1, settings.getInt(wifi, 0))
        assertNotNull(store.load())

        controller.release("mirror")
        assertEquals(0, settings.getInt(wifi, -1))
        assertEquals(0, settings.getInt(dev, -1))
        assertNull(store.load())
    }

    @Test
    fun releasingOneHolderWhileTheOtherLooksUpThePortLeavesTheOtherAttemptValid() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val gates = listOf(CompletableDeferred<AdbPortLookup>(), CompletableDeferred<AdbPortLookup>())
        var next = 0
        val controller = controller(settings, store, lookup = { gates[next++].await() })
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        val migration = async { controller.enable("migration", "pc-1", controller.currentEpoch, true, this@runBlocking) }
        delay(30L)
        val mirror = async { controller.enable("mirror", "pc-1", controller.currentEpoch, true, this@runBlocking) }
        delay(30L)

        gates[0].complete(AdbPortLookup.Found(1111))
        assertEquals(WirelessResult.Ready(1111), migration.await())
        controller.release("migration")
        assertEquals(1, settings.getInt(wifi, 0))

        gates[1].complete(AdbPortLookup.Found(2222))
        assertEquals(WirelessResult.Ready(2222), mirror.await())
        assertEquals(1, settings.getInt(wifi, 0))
        assertNotNull(store.load())

        controller.release("mirror")
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun everyAttemptThatFailsOrIsSupersededLeavesNoHolderAndTheSettingsRestored() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val gates = List(3) { CompletableDeferred<AdbPortLookup>() }
        var next = 0
        val controller = controller(settings, store, lookup = { gates[next++].await() })
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        val migration = async { controller.enable("migration", "pc-1", controller.currentEpoch, true, this@runBlocking) }
        delay(30L)
        val first = async { controller.enable("mirror", "pc-1", controller.currentEpoch, true, this@runBlocking) }
        delay(30L)
        val second = async { controller.enable("mirror", "pc-1", controller.currentEpoch, true, this@runBlocking) }
        delay(30L)

        gates[1].complete(AdbPortLookup.Found(2222))
        assertEquals(WirelessResult.Failed("unavailable"), first.await())
        assertEquals(1, settings.getInt(wifi, 0))

        controller.sessionEnded(this)
        gates[0].complete(AdbPortLookup.Found(1111))
        gates[2].complete(AdbPortLookup.Found(3333))
        assertEquals(WirelessResult.Failed("unavailable"), migration.await())
        assertEquals(WirelessResult.Failed("unavailable"), second.await())
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    private suspend fun CoroutineScope.migration(controller: WirelessDebuggingController): WirelessResult =
        controller.enable("migration", "pc-1", controller.currentEpoch, true, this, wifiFlagOnly = true)

    @Test
    fun migrationAloneChangesOnlyTheWifiFlagAndRestoresIt() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store)
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Ready(37123), migration(controller))
        assertEquals(listOf(wifi to 1), settings.writes)
        assertEquals(0, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(adb, -1))

        controller.release("migration")
        assertEquals(listOf(wifi to 1, wifi to 0), settings.writes)
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun migrationLeavesAnotherSettingTheUserSwitchedOnDuringItAlone() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store)
        controller.sessionConnected("pc-1", RouteKind.WiFi, this)
        assertEquals(WirelessResult.Ready(37123), migration(controller))
        settings.values[dev] = 1

        controller.release("migration")
        assertEquals(1, settings.getInt(dev, -1))
        assertEquals(0, settings.getInt(wifi, -1))
        assertNull(store.load())
    }

    @Test
    fun migrationAndMirrorRestoreEverythingToTheOriginalValuesInEveryOrder() = runBlocking {
        for (migrationFirst in listOf(true, false)) {
            for (releaseMigrationFirst in listOf(true, false)) {
                val settings = FakeGlobalSettings(0, 1, 0)
                val store = MemorySnapshotStore()
                val controller = controller(settings, store)
                controller.sessionConnected("pc-1", RouteKind.WiFi, this)
                if (migrationFirst) {
                    assertEquals(WirelessResult.Ready(37123), migration(controller))
                    assertEquals(WirelessResult.Ready(37123), controller.enable("mirror", "pc-1", controller.currentEpoch, true, this))
                } else {
                    assertEquals(WirelessResult.Ready(37123), controller.enable("mirror", "pc-1", controller.currentEpoch, true, this))
                    assertEquals(WirelessResult.Ready(37123), migration(controller))
                }
                val label = "migrationFirst=$migrationFirst releaseMigrationFirst=$releaseMigrationFirst"
                assertEquals(label, WirelessSnapshot(0, 1, 0), store.load())
                assertEquals(label, 1, settings.getInt(dev, -1))

                controller.release(if (releaseMigrationFirst) "migration" else "mirror")
                assertNotNull(label, store.load())
                controller.release(if (releaseMigrationFirst) "mirror" else "migration")
                assertEquals(label, 0, settings.getInt(dev, -1))
                assertEquals(label, 1, settings.getInt(adb, -1))
                assertEquals(label, 0, settings.getInt(wifi, -1))
                assertNull(label, store.load())
            }
        }
    }

    @Test
    fun releasingAHolderThatIsNotHeldChangesNothing() = runBlocking {
        val settings = FakeGlobalSettings(0, 0, 0)
        val store = MemorySnapshotStore()
        val controller = controller(settings, store, graceMillis = 5_000L)
        assertEquals(WirelessResult.Ready(37123), mirror(controller))
        controller.sessionEnded(this)
        controller.release("migration")
        assertEquals(1, settings.getInt(wifi, 0))
        controller.onScreenIdle()
        assertEquals(0, settings.getInt(wifi, -1))
    }

    @Test
    fun unavailableReasonNamesWhichRequirementIsMissing() {
        assertNull(scrcpyUnavailableReason(onWifi = true, hasExtras = true))
        assertEquals(R.string.screen_scrcpy_needs_extras, scrcpyUnavailableReason(onWifi = true, hasExtras = false))
        assertEquals(R.string.screen_scrcpy_needs_wifi, scrcpyUnavailableReason(onWifi = false, hasExtras = true))
        assertEquals(R.string.screen_scrcpy_needs_both, scrcpyUnavailableReason(onWifi = false, hasExtras = false))
    }
}
