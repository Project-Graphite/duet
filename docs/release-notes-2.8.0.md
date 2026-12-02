Duet 2.8.0 is a clean-up of both apps: fewer, clearer pages, settings where you expect them, a
rebuilt remote desktop viewer, and a fix for portrait monitors.

## What's new

- **Eleven pages on Windows instead of eighteen:** Home, Screens, Audio, Camera, Messages, Calls,
  Notifications, Photos, Files, Phone and Settings. Screens holds the phone's screen and PC screen;
  Audio holds the phone's media player; Phone holds clipboard, Do Not Disturb, ring and lock,
  Hands-free extras and the phone's details; Settings holds About and updates.
- **Settings sit on their page:** no more gear buttons or settings sheets.
- **One "Show phone screen":** choose Duet, scrcpy (Wi-Fi) or scrcpy (USB) on the Screens page, and
  the button, the tray and Home all start that method.
- **A clearer phone app:** four tabs (Home, PC, Files, Settings). Home has six quick actions and a
  Features list where each feature shows its state and opens its settings; nothing hides behind a
  long press. The PC tab has PC screen, Ring PC, Lock PC, PC media and the PC's details.
- **A rebuilt PC screen viewer:** a drawer for input mode, keyboard, display, sound, quality and
  Disconnect; a readable default view when the phone and the monitor face different ways; a
  keyboard that no longer shrinks the picture; keycaps that show armed and locked modifiers.
- **Portrait monitors work:** PC screen can now show a rotated monitor.
- **The same words and the same controls on both apps.**

## What changes for you

- **Things moved.** USB mirroring is the "scrcpy (USB)" choice on Screens. Now playing is on Audio.
  Clipboard, Find my device and Hands-free extras are on Phone. About is in Settings. Overview is
  called Home.
- **On the phone, tap a row under Features** for a feature's settings; long-pressing a quick action
  no longer does anything. Camera, Ring PC and Do Not Disturb are no longer quick actions: Camera
  and Do Not Disturb are under Features, Ring PC is on the PC tab.
- **In the viewer, Back opens the drawer** instead of leaving; Disconnect is at the bottom of it.
  A landscape PC on a portrait phone opens zoomed in; "Fit to screen" in the drawer shows the whole
  desktop.

## Upgrading

Open About in Duet for Windows (in 2.7.0 it is still its own page), choose **Check now**, then
**Download and install**; it shows its progress and starts the install. The phone then offers its
update. Update both: 2.8.0 apps expect each other. On anything older than 1.4.0, install
`Duet-Setup-2.8.0.exe` and `Duet-2.8.0.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.8.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
