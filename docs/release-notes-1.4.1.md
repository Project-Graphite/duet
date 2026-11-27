Duet 1.4.1 polishes both apps and hardens Duet for Windows.

## What's new

- **Phone app:** one choice control everywhere, a segmented row or a sheet with options; proper
  expandable sections; one subtle tap highlight shaped to what you tap; switches you can see when
  they are off; consistent buttons; layouts that hold at the largest text size.
- **Windows app:** hover and pressed states on every control, a dark tray menu and ring window,
  "Forget this phone" confirmed in place, a window that fits the screen at high scaling, and a
  shorter mirror window title.

## Fixes

- The updater handles unexpected network answers, keeps the checked setup file locked until it
  runs, refuses a redirected updates folder, and brings Duet back if a silent update fails.
- Received files with reserved Windows names or hidden text-direction characters are saved safely.
- Duet for Windows stays up on a full disk, a network switch, an edited settings file or an odd
  value from the phone.

## Upgrading

On 1.4.0, open About in Duet for Windows and choose **Install and restart**; the phone then offers
its update. On anything older, install `Duet-Setup-1.4.1.exe` and `Duet-1.4.1.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-1.4.1.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
