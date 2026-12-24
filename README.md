![Duet for Windows: six tiles for the phone's screen, sound, camera and more, one list of texts, calls and notifications, and what is playing, photos and files beside it](.images/windows-home.png)

# Duet

Duet puts your Android phone on your Windows PC: its screen, sound, camera, notifications, files and
clipboard. It is two small apps, Duet for Windows and Duet for Android, that find each other on your
Wi-Fi or over Bluetooth and talk directly. No account and no cable.

## What it does

- Shows the phone's screen on the PC, and lets you control it with mouse and keyboard.
- Plays the phone's sound on the PC, and uses the phone as a webcam on Windows 11.
- Shows the phone's notifications, SMS messages, calls and photos on the PC.
- Sends files both ways, and syncs the clipboard.
- Lets the phone view and control the PC's screen. This is off by default and can be turned on only at the PC.
- Away mode, off by default, keeps the phone connected from another network: through a [relay](relay/README.md)
  that you or someone you know runs, or straight to your PC.

## How it works

```mermaid
flowchart LR
    Phone["Duet for Android"] <-->|"Wi-Fi or Bluetooth<br>paired, encrypted"| PC["Duet for Windows"]
    Phone <-.->|"Away mode:<br>direct to your PC"| PC
    Phone <-.-> Relay["Your relay<br>invite only"] <-.-> PC
```

You pair the two apps once by checking that both show the same code. After that every connection is
encrypted and pinned to the paired device. A relay only passes the encrypted bytes along; it can't
read them. See [PRIVACY.md](PRIVACY.md) for details and [SECURITY.md](SECURITY.md) for the trust
model.

## Walkthrough

| | |
| :---: | :---: |
| ![The Screens page, where you choose how to show the phone's screen](.images/windows-screens.png) | ![The Phone page with clipboard sync, Do Not Disturb and the phone's details](.images/windows-phone.png) |
| Screens: show and control the phone, and let it view the PC | Phone: clipboard, Do Not Disturb and the phone's details |
| ![The Notifications page with the feed and its settings](.images/windows-notifications.png) | ![The Files page with a picture from the phone open in the preview pane](.images/windows-preview.png) |
| Notifications: from the phone, with their actions | Files: browse and preview the phone's storage |

| | | |
| :---: | :---: | :---: |
| ![Duet for Android: Home with the PC's displays, four buttons, Stagehand's shortcuts and what the PC is playing](.images/android-home.png) | ![The Sharing page with a switch for each thing the PC can use from the phone](.images/android-sharing.png) | ![The PC screen viewer with its session drawer open](.images/android-viewer.png) |
| Home | Sharing, in Settings | Viewing the PC's screen |

## Install

Download both from the [latest release](https://github.com/Project-Graphite/duet/releases/latest).

- **Windows 10 or 11 (64-bit):** run `Duet-Setup-x.y.z.exe`. It asks for administrator rights once.
- **Android 8 or later:** open the release on the phone, download `Duet-x.y.z.apk` and install it.

Open Duet on both, choose your phone on the PC, check that both show the same code, and tap **Pair**.

The downloads are not code-signed yet, so Windows SmartScreen and Android will warn about them.
Releases are built by GitHub Actions and carry a build attestation:
`gh attestation verify Duet-Setup-x.y.z.exe --repo Project-Graphite/duet`.

## Build and test

- Windows: `windows\build.ps1` (add `-Setup` for the installer). Needs Visual Studio Build Tools with the MSVC C++ x64 tools, a Windows 11 SDK and Inno Setup 6.
- Android: `android\gradlew.bat assembleDebug`, with JDK 17 or later and the Android SDK.
- Tests: `tests\e2e\run.ps1` runs the end-to-end scenarios against a fake phone.
- Relay: `npm test` in `relay`, with Node 22.24 or later. To run your own, see [relay/README.md](relay/README.md).

More in [CONTRIBUTING.md](CONTRIBUTING.md). Changes: [CHANGELOG.md](CHANGELOG.md).

## Licence

MIT, see [LICENSE](LICENSE). Third-party software: [NOTICE](NOTICE) and [legal/](legal). Terms: [TERMS.md](TERMS.md).

Duet is an independent project, not affiliated with Google, Samsung, Microsoft, Genymobile or Anthropic.
Part of [Project Graphite](https://project-graphite.com).
