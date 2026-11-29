# Duet

Duet puts your Android phone on your Windows PC: its screen, sound, camera, notifications, files
and clipboard. Two small apps, **Duet for Windows** and **Duet for Android**, find each other on
your Wi-Fi or over Bluetooth and talk directly. No account and no cable, and no server unless you
add your own relay for Away mode.

![Duet for Windows: the dashboard with the phone, quick actions, messages, calls and photos](.images/windows-overview.png)

## Get it

Download both from the [latest release](https://github.com/Project-Graphite/duet/releases/latest).

- **Windows 10 or 11 (64-bit):** run `Duet-Setup-x.y.z.exe`. It installs Duet for everyone on the
  PC into `C:\Program Files\Duet`, which is why Windows asks for administrator rights once. You
  accept the licence and confirm you read the privacy policy and terms; then choose whether Duet
  starts when you sign in, adds a desktop shortcut and, on Windows 11, offers the phone as a camera.
  For a silent install, run it with `/VERYSILENT /TASKS=startup,camera`.
- **Android 8 or later:** open the release on the phone, download `Duet-x.y.z.apk` and install it.
  Duet asks only for what you use, when you first use it: nearby devices to find the PC,
  notifications, the camera, audio recording (to share the phone's sound), notification access.

Then open Duet on both, choose your phone on the PC, check that both show the same code, and tap
**Pair**.

After this, Duet updates itself, and the phone app updates from the PC.

## Is it safe to install?

- **The downloads are not code-signed yet.** Your browser, Windows SmartScreen and Android warn
  about files like these. Android warns about any app installed from a file, and Google Play Protect
  may block it in some regions.
- **Check that a download is genuine.** Releases are built by GitHub Actions from this repository
  and carry a build attestation. Run `gh attestation verify Duet-Setup-x.y.z.exe --repo
  Project-Graphite/duet`, or compare `Get-FileHash Duet-Setup-x.y.z.exe` with the SHA-256 that
  GitHub shows next to the file on the release page.
- **What it does with your data:** nothing leaves your two devices, except encrypted through a
  relay you set up yourself if you turn Away mode on. See [PRIVACY.md](PRIVACY.md).
  To report a security problem, see [SECURITY.md](SECURITY.md).

## What it does

| Feature | |
| :--- | :--- |
| Screen | The phone's screen in a window on the PC, up to 120 frames per second where the phone allows. Use it with mouse and keyboard once control is on |
| PC screen | View and control the PC's screen from the phone with touch and a keyboard. Off by default, switched on only at the PC, and asks for your phone's screen lock or fingerprint before every session |
| Audio | The phone's sound through the PC, uncompressed over Wi-Fi or as Bluetooth audio. The phone goes silent by default |
| Camera | The phone as a webcam for any app on Windows 11: back or front, 30 or 60 fps where the phone offers it |
| Files | Send files either way, into `Downloads\Duet` on the PC and `Downloads/Duet` on the phone, or drop them on the phone's screen window. Browse the phone's storage from the PC: open, copy, upload, rename, delete |
| Messages | Your SMS conversations on the PC: read, reply, start new ones; MMS pictures shown. No RCS sending |
| Calls | Dial, search contacts, call history, and answer or decline incoming calls from the PC. The call's sound stays on the phone |
| Photos | The phone's recent photos and screenshots: open, save, copy, drag out, delete, edit a screenshot in Snipping Tool |
| Now playing | What plays on the phone, with cover art, play, pause, skip and seek |
| Clipboard | Sync Off, PC to phone, Phone to PC or Both ways, plus **Copy to PC** in the text selection menu of other apps on the phone. Phone to PC: see the limit below |
| Notifications | Phone notifications on the PC with their actions, replies and dismiss both ways, per app: off, feed or banner. Do Not Disturb from either side |
| Find my device | Ring the phone from the PC, or ring and lock the PC from the phone |
| Device information | Each app shows the other device's details: battery, storage, display, network, versions |
| Away mode | Stay connected over the internet through a relay you run yourself when the phone and PC are not on the same network. Off by default and end-to-end encrypted. See below for what works away |
| Safe for banking apps | On by default on the phone. Keeps Duet's accessibility service off unless the PC is controlling the phone at that moment, and offers to turn off USB debugging, for banking apps such as InstaPay |

Settings such as audio route, camera, smoothness and clipboard sync are shared: change them on
either device and the other follows. The phone can also start the screen and audio from its app,
quick-settings tiles and shortcuts.

| | |
| :---: | :---: |
| ![The Screen page with smoothness, sharpness and quality](.images/windows-screen.png) | ![The Camera page with which camera, orientation, quality and frame rate](.images/windows-camera.png) |
| ![The Phone page with model, battery, storage, display and network](.images/windows-phone.png) | ![Duet for Android: the paired PC, quick actions and what is left to set up](.images/android-home.png) |
| ![The PC screen page with the switch that allows the phone to view and control the PC](.images/windows-pc-screen.png) | ![The Overview while connected in Away mode](.images/windows-away.png) |

**Wi-Fi or Bluetooth:** Duet uses Wi-Fi when both are on the same network and Bluetooth otherwise.
Notifications, files, clipboard, ringing and Bluetooth audio work over both; the screen, the camera
and Wi-Fi audio need Wi-Fi.

**Away mode:** Off by default. Duet comes with no relay: you run your own from [`relay\`](relay)
(it fits Cloudflare's free plan), enter its address in Duet for Windows under Settings, Away, and
switch Away mode on. When the phone and PC cannot reach each other on Wi-Fi or Bluetooth, both then
connect out to that relay; the same end-to-end encrypted, pinned connection runs through it
unchanged, so the relay cannot read it. Clipboard text, notifications, text messages, calls (audio
stays on the phone), now playing, Do Not Disturb, ring, lock PC, phone status and information,
Beacon agents and PC screen (at lower quality) work away. Audio, the phone's screen, camera, files,
photos, pictures in messages and the clipboard, phone storage, updates, hands-free setup and
pairing need the same network.

**Before the first share** the phone shows a short "Before you share" page and asks you to agree.

## Hands-free extras

Optional. A one-time step with a USB cable (and USB debugging on the phone) from the **Hands-free
extras** page on the PC removes the prompts on the phone:

- the screen and audio start without Android's sharing dialog;
- the PC can start the screen, audio and camera while the phone is in your pocket;
- Duet turns on its control service (Duet control) only while the PC shows the screen.

Afterwards you can unplug the cable and turn USB debugging off. Without the extras, you can still
turn on Duet control yourself under the phone's Accessibility settings if you turn Safe for banking
apps off.

## Extensions: Beacon

If you run [Beacon](https://github.com/Project-Graphite/beacon) for Claude agents on the PC, Duet
can show those agents on the phone: what they are doing, their requests to approve or deny, and a
box to send them prompts. It is off by default; turn it on at the PC under **Settings ›
Extensions**.

**Be careful:** with it on, the paired phone can approve agent requests and send prompts, which is
as powerful as sitting at the PC.

| | |
| :---: | :---: |
| ![The Extensions section in the PC's settings, with Beacon on](.images/windows-extensions.png) | ![The Claude agents page on the phone, with a request to allow or deny](.images/android-agents.png) |

## Known limits

- The downloads are not code-signed yet (see above).
- **Clipboard, phone to PC:** while Safe for banking apps is on (the default), copying from the
  phone to the PC is manual: select text and choose **Copy to PC**, tap **Send clipboard**
  (notification, app or shortcut), share text to Duet, or copy in the mirror window while control is
  on. With Safe for banking apps off, Android still limits automatic reads to when you copy with
  Duet control on or open Duet.
- 120 fps for the screen and 60 fps for the camera depend on the phone.
- Apps that block audio capture stay silent on the PC. The phone's screen stays on while the PC
  shows it.
- PC screen works only while the PC is unlocked, and cannot show or control administrator prompts.
- Using the phone from the PC needs Duet control (the accessibility service), which requires
  Hands-free extras while Safe for banking apps is on.
- The camera needs Windows 11.
- USB mirroring, the older scrcpy-based mirror, needs USB debugging and a cable.

## Code signing policy

Releases are built by GitHub Actions from this repository, from a tagged commit, and published on
the repository's releases page with a build attestation. The Windows setup and its files are
currently **not code-signed**. The Android APK is signed with the project's own Android key, as
Android requires.

- Maintainers and release approvers: the repository owner, Project Graphite.
- Privacy: Duet collects nothing; see [PRIVACY.md](PRIVACY.md).

## Build and test

- Windows: `windows\build.ps1` (add `-Setup` for the installer, `-SkipNative` to reuse the C++
  components). Needs Visual Studio Build Tools with MSBuild and the MSVC C++ x64 tools, a Windows
  11 SDK and Inno Setup 6.
- Android: `android\gradlew.bat assembleDebug`, with JDK 17 or later and the Android SDK.
- Tests: `tests\e2e\run.ps1` runs the end-to-end scenarios against a fake phone.

Details, the code structure and how to propose a change: [CONTRIBUTING.md](CONTRIBUTING.md).
Every message between the apps: [docs/protocol.md](docs/protocol.md). Changes:
[CHANGELOG.md](CHANGELOG.md).

## Licence and legal

MIT, see [LICENSE](LICENSE). Third-party software and its licences: [NOTICE](NOTICE) and
[legal/](legal). Privacy: [PRIVACY.md](PRIVACY.md). Terms of use: [TERMS.md](TERMS.md).

Duet is an independent project, not affiliated with Google, Samsung, Microsoft, Genymobile or
Anthropic.
