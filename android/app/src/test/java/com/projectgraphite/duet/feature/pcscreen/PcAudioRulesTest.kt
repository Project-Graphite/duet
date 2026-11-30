package com.projectgraphite.duet.feature.pcscreen

import com.projectgraphite.duet.core.RouteKind
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PcAudioRulesTest {
    @Test
    fun startsOnlyDuringALiveViewingWhenSoundIsOnAndPhoneAudioIsIdle() {
        assertTrue(canStartPcAudio(sameSession = true, showing = true, enabled = true, soundWanted = true, phoneAudioBlocked = false, hasAudio = false))
        assertFalse(canStartPcAudio(sameSession = false, showing = true, enabled = true, soundWanted = true, phoneAudioBlocked = false, hasAudio = false))
        assertFalse(canStartPcAudio(sameSession = true, showing = false, enabled = true, soundWanted = true, phoneAudioBlocked = false, hasAudio = false))
        assertFalse(canStartPcAudio(sameSession = true, showing = true, enabled = false, soundWanted = true, phoneAudioBlocked = false, hasAudio = false))
        assertFalse(canStartPcAudio(sameSession = true, showing = true, enabled = true, soundWanted = false, phoneAudioBlocked = false, hasAudio = false))
        assertFalse(canStartPcAudio(sameSession = true, showing = true, enabled = true, soundWanted = true, phoneAudioBlocked = true, hasAudio = false))
        assertFalse(canStartPcAudio(sameSession = true, showing = true, enabled = true, soundWanted = true, phoneAudioBlocked = false, hasAudio = true))
    }

    @Test
    fun awayPipeIsWantedOnlyForAPendingAudioRequestOnTheLiveViewingSession() {
        assertTrue(pcAudioPipeWanted(sameSession = true, viewingLive = true, audioPending = true, phoneAudioBlocked = false))
        assertFalse(pcAudioPipeWanted(sameSession = false, viewingLive = true, audioPending = true, phoneAudioBlocked = false))
        assertFalse(pcAudioPipeWanted(sameSession = true, viewingLive = false, audioPending = true, phoneAudioBlocked = false))
        assertFalse(pcAudioPipeWanted(sameSession = true, viewingLive = true, audioPending = false, phoneAudioBlocked = false))
        assertFalse(pcAudioPipeWanted(sameSession = true, viewingLive = true, audioPending = true, phoneAudioBlocked = true))
    }

    @Test
    fun admitsStreamsOnlyForTheActiveViewingAndRouteCodec() {
        assertNull(pcAudioStreamRefusal(RouteKind.WiFi, "pcm", null, sameSession = true, viewingLive = true, audioMatches = true, phoneAudioBlocked = false))
        assertNull(pcAudioStreamRefusal(RouteKind.WiFi, "aac", 96_000, sameSession = true, viewingLive = true, audioMatches = true, phoneAudioBlocked = false))
        assertNull(pcAudioStreamRefusal(RouteKind.Away, "aac", 96_000, sameSession = true, viewingLive = true, audioMatches = true, phoneAudioBlocked = false))

        assertEquals("unavailable", pcAudioStreamRefusal(RouteKind.Away, "pcm", null, sameSession = true, viewingLive = true, audioMatches = true, phoneAudioBlocked = false))
        assertEquals("unavailable", pcAudioStreamRefusal(RouteKind.Away, "aac", 192_000, sameSession = true, viewingLive = true, audioMatches = true, phoneAudioBlocked = false))
        assertEquals("busy", pcAudioStreamRefusal(RouteKind.WiFi, "pcm", null, sameSession = true, viewingLive = true, audioMatches = true, phoneAudioBlocked = true))
        assertEquals("unavailable", pcAudioStreamRefusal(RouteKind.WiFi, "pcm", null, sameSession = false, viewingLive = true, audioMatches = true, phoneAudioBlocked = false))
        assertEquals("unavailable", pcAudioStreamRefusal(RouteKind.WiFi, "pcm", null, sameSession = true, viewingLive = false, audioMatches = true, phoneAudioBlocked = false))
        assertEquals("unavailable", pcAudioStreamRefusal(RouteKind.WiFi, "pcm", null, sameSession = true, viewingLive = true, audioMatches = false, phoneAudioBlocked = false))
    }

    @Test
    fun soundSwitchShowsOffOnceSoundStoppedByItselfSoOneTapRestartsIt() {
        assertTrue(pcSoundSwitchOn(soundWanted = true, phoneAudioBlocked = false, audioActive = true, showing = true))
        assertTrue(pcSoundSwitchOn(soundWanted = true, phoneAudioBlocked = false, audioActive = false, showing = false))
        assertFalse(pcSoundSwitchOn(soundWanted = true, phoneAudioBlocked = false, audioActive = false, showing = true))
        assertFalse(pcSoundSwitchOn(soundWanted = false, phoneAudioBlocked = false, audioActive = true, showing = true))
        assertFalse(pcSoundSwitchOn(soundWanted = true, phoneAudioBlocked = true, audioActive = true, showing = true))
    }

    @Test
    fun pcAudioStateStopsOnlyMatchingOrDisabledAudioRequests() {
        assertEquals("disabled", pcAudioStateStopReason(PcAudioState("idle", enabled = false), activeRequest = 3L, stoppedLocally = 0L))
        assertEquals("capture-lost", pcAudioStateStopReason(PcAudioState("idle", enabled = true, request = 3L, error = "capture-lost"), activeRequest = 3L, stoppedLocally = 0L))
        assertEquals("stopped-on-pc", pcAudioStateStopReason(PcAudioState("idle", enabled = true, request = 3L), activeRequest = 3L, stoppedLocally = 0L))
        assertNull(pcAudioStateStopReason(PcAudioState("idle", enabled = true, request = 3L), activeRequest = 3L, stoppedLocally = 3L))
        assertNull(pcAudioStateStopReason(PcAudioState("idle", enabled = true, request = 2L, error = "timeout"), activeRequest = 3L, stoppedLocally = 0L))
        assertNull(pcAudioStateStopReason(PcAudioState("on", enabled = true, request = 3L), activeRequest = 3L, stoppedLocally = 0L))
        assertNull(pcAudioStateStopReason(PcAudioState("unknown", enabled = false, request = 3L, error = "unavailable"), activeRequest = 3L, stoppedLocally = 0L))
        assertNull(pcAudioStateStopReason(PcAudioState("idle", enabled = false), activeRequest = null, stoppedLocally = 0L))
    }
}
