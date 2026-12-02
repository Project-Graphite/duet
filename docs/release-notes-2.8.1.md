Duet 2.8.1 improves mirroring on both apps and adds automatic selection for phone audio.

## What's new

- Built-in phone mirroring stays connected through idle video gaps and handles rotation and
  quick restarts more reliably. Windows releases a drag when the mirror window loses capture.
- To mirror with the phone display off, select either scrcpy mode on **Screens** and enable
  **Keep the phone display dark**. The phone stays powered on. Left Alt+O darkens the display
  during a scrcpy session.
- PC screen can use Windows Graphics Capture when Desktop Duplication fails. The Android viewer
  checks the actual stream size and lets you pick another display after a failed attempt.
- **Automatic** phone audio prefers paired Bluetooth. Wi-Fi playback uses Android's capture
  approval. Existing audio preferences carry over.

## Upgrading

Duet for Windows checks for updates automatically when enabled. To check immediately, open
**Settings → About → Check now**. Choose **Download and install** when offered. Duet for Windows
offers the Android update when the phone connects locally.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
