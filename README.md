# Duet

Duet puts your Android phone on your Windows PC: its screen, sound, camera, notifications, files
and clipboard. Two small apps, **Duet for Windows** and **Duet for Android**, find each other on
your Wi-Fi or over Bluetooth and talk directly. No account, no cable and no server: with Away mode
on, the phone connects straight to your PC over the internet.

![Duet for Windows: Home with the quick actions, status, messages, calls, photos and notifications](.images/windows-home.png)

## Get it

Download both from the [latest release](https://github.com/Project-Graphite/duet/releases/latest).

- **Windows 10 or 11 (64-bit):** run `Duet-Setup-x.y.z.exe`. It installs Duet for everyone on the
  PC into `C:\Program Files\Duet`, which is why Windows asks for administrator rights once. You
  accept the licence and confirm you read the privacy policy and terms; then choose whether Duet
  starts when you sign in, adds a desktop shortcut and, on Windows 11, offers the phone as a camera.
  Setup also adds a Windows Firewall rule for Away mode and a Windows service for the lock screen
  option; the port stays closed and the service stays disabled until you turn those on in Duet.
  For a silent install, run it with `/VERYSILENT /TASKS=startup,camera`.
- **Android 8 or later:** open the release on the phone, download `Duet-x.y.z.apk` and install it.
  Duet asks only for what you use, when you first use it: nearby devices to find the PC,
  notifications, the camera, audio recording (to share the phone's sound), notification access.

Then open Duet on both, choose your phone on the PC, check that both show the same code, and tap
**Pair**.

After this, Duet updates itself, and the phone app updates from the PC. **Check now** under
Settings, About and updates, shows the new version and what changed before anything is downloaded;
**Download and install** then shows its progress.

## Is it safe to install?

- **The downloads are not code-signed yet.** Your browser, Windows SmartScreen and Android warn
  about files like these. Android warns about any app installed from a file, and Google Play Protect
  may block it in some regions.
- **Check that a download is genuine.** Releases are built by GitHub Actions from this repository
  and carry a build attestation. Run `gh attestation verify Duet-Setup-x.y.z.exe --repo
  Project-Graphite/duet`, or compare `Get-FileHash Duet-Setup-x.y.z.exe` with the SHA-256 that
  GitHub shows next to the file on the release page.
- **What it does with your data:** nothing leaves your two devices. With Away mode on, the same
  encrypted connection runs directly between them over the internet. See [PRIVACY.md](PRIVACY.md).
  To report a security problem, see [SECURITY.md](SECURITY.md).
- **Two options are powerful and off by default:** Away mode opens one port on your router, and
  "Also at the lock screen and administrator prompts" runs a Windows service with system rights.
  Read what each means below before turning it on.

## What it does

| Feature | |
| :--- | :--- |
| Phone screen | The phone's screen in a window on the PC, up to 120 frames per second where the phone allows. Use it with mouse and keyboard once control is on. One choice on the Screens page picks how: Duet's own stream, scrcpy over Wi-Fi or scrcpy over a USB cable |
| PC screen | View and control the PC's screen from the phone: all displays in one picture, or only the ones you choose, with Trackpad or Touch mode, a key strip, pinch to zoom, and a session drawer for displays, quality, sound and Disconnect. **PC sound** mutes the captured Windows output while sound plays on the phone. PC screen is off by default, can be enabled only at the PC, and asks for your phone's screen lock or fingerprint. An extra PC-only switch adds the lock screen, administrator prompts and Ctrl+Alt+Del |
| Audio | The phone's sound through the PC. Choose **Wi-Fi (scrcpy)** for uncompressed audio without the screen-sharing prompt on Android 11 or later, with Hands-free extras set up once over USB. **Wi-Fi capture** uses Android's sharing prompt. Automatic prefers paired Bluetooth when available. Both Wi-Fi modes support volume control from either device and from the Android notification while forwarding |
| Camera | The phone as a webcam for any app on Windows 11: back or front, 30 or 60 fps where the phone offers it |
| Files | Send files either way, into `Downloads\Duet` on the PC and `Downloads/Duet` on the phone, or drop them on the phone's screen window. Browse the phone's storage from the PC: preview, open, copy, upload, rename, delete |
| Messages | Your SMS conversations on the PC: read, reply, start new ones; MMS pictures shown. No RCS sending |
| Calls | Dial, search contacts, call history, and answer or decline incoming calls from the PC. The call's sound stays on the phone |
| Photos | The phone's recent photos, screenshots and videos: preview, open, save, copy, drag out, delete, edit a screenshot in Snipping Tool |
| Previews | Pictures, video, audio, text and PDF from the phone open in a pane inside Files and Photos on the PC, without saving a copy first |
| Phone media | What plays on the phone, with cover art, play, pause, skip and seek, on the Audio page |
| PC media | The other way round: on the phone's PC tab, previous, play or pause, next, volume down, mute and volume up for the PC |
| Open on PC | Share a link from any app on the phone to **Open on PC**, tap Open in Duet's confirmation, and it opens in the PC's browser. A locked PC never opens it |
| Clipboard | Sync Off, PC to phone, Phone to PC or Both ways, plus **Copy to PC** in the text selection menu of other apps on the phone. Phone to PC: see the limit below |
| Notifications | Phone notifications on the PC with their actions, replies and dismiss both ways, per app: off, feed or banner. Do Not Disturb from either side |
| Ring and lock | Ring the phone from the PC, or ring and lock the PC from the phone |
| Device information | Each app shows the other device's details: battery, storage, display, network, versions. The phone's PC tab also shows whether the PC is locked or in use, how long it has been idle, and its processor, memory and disk |
| Away mode | Stay connected when the phone and PC are on different networks. The phone connects straight to your PC over the internet, with no relay or other service in between. Off by default and switched on only at the PC. See below |
| Safe for banking apps | On by default on the phone. Keeps Duet's accessibility service off unless the PC is controlling the phone at that moment, and offers to turn off USB debugging, for banking apps such as InstaPay |

Settings such as audio route, camera, smoothness and clipboard sync are shared: change them on
either device and the other follows. The phone can also start the screen and audio from its app,
quick-settings tiles and shortcuts. **Only selected features**, under Settings on either device,
keeps the features you choose and removes every other one from both apps.

Both apps fit the screen they are on. Duet for Windows uses the whole window, with more columns on
a large display, and **Interface size** under Settings (90% to 150%, or Ctrl+Plus, Ctrl+Minus and
Ctrl+0) makes everything larger or smaller; it reopens where you left it. Duet for Android follows
the phone's font and display size and uses two columns in landscape and on wide screens.

**Where things are.** Duet for Windows has eleven pages: Home, Screens (the phone's screen and PC
screen), Audio (with the phone's media), Camera, Messages, Calls, Notifications, Photos, Files,
Phone (clipboard, Do Not Disturb, ring and lock, Hands-free extras and the phone's details) and
Settings (with About and updates). Every setting sits on its page. Duet for Android has four tabs:
Home (six quick actions and a Features list where each feature shows its state and opens its
settings), PC (PC screen, Ring PC, Lock PC, PC media and the PC's details), Files and Settings.

| | |
| :---: | :---: |
| ![The Screens page: how to show the phone's screen, and the switches that let the phone view and control the PC](.images/windows-screens.png) | ![The Phone page with clipboard sync, Do Not Disturb, Hands-free extras and the phone's details](.images/windows-phone.png) |
| ![The Notifications page with the feed and its settings](.images/windows-notifications.png) | ![The Camera page with its state and settings](.images/windows-camera.png) |
| ![The Files page with a picture from the phone open in the preview pane](.images/windows-preview.png) | ![Home while connected in Away mode, directly over the internet](.images/windows-away.png) |

| | | |
| :---: | :---: | :---: |
| ![Duet for Android: Home with the quick actions and the Features list](.images/android-home.png) | ![The PC tab with PC screen, Ring PC, Lock PC, PC media and the PC's details](.images/android-pc.png) | ![The PC screen viewer with its session drawer open](.images/android-viewer.png) |

**Wi-Fi or Bluetooth:** Duet uses Wi-Fi when both are on the same network and Bluetooth otherwise.
Notifications, files, clipboard, ringing and Bluetooth audio work over both; the screen, the camera
and Wi-Fi audio need Wi-Fi.

**Away mode:** Off by default. Switch it on in Duet for Windows under Settings, Away mode, with "Connect
over" set to Auto; the phone cannot switch it on. Duet then listens on TCP port 47824 and asks your
router, through UPnP, to forward one port to it. If the router does not do that, forward TCP 47824
to the PC yourself. When the phone and PC cannot reach each other on Wi-Fi or Bluetooth, the phone
connects to your home address directly: it has to prove it holds the pairing secret before the PC
answers at all, and then the same end-to-end encrypted, pinned connection runs as at home. No relay
and no outside service is involved.

- Everything works away except pairing, Hands-free setup, scrcpy over USB, scrcpy over Wi-Fi and
  handing the phone its update, which need the same network. Video is capped at 1280 pixels, 30
  frames per second and 3 Mbit/s, and may use mobile data.
- It needs an internet connection with a public address (not one shared by your provider), and a
  home address that does not change while you are away: the phone learns a new address only when
  it next connects at home. If you have a host name for your home, enter it under Custom address.
- The port is open on your router only while Away mode is on. If Duet is closed unexpectedly, the
  forward can stay until Duet next runs.

**Lock screen and administrator prompts:** Normally PC screen ends when the PC locks and cannot
show administrator prompts. The PC-only switch "Also at the lock screen and administrator prompts"
changes that and adds Ctrl+Alt+Del on the phone. It asks Windows for administrator approval once
and enables a Windows service that runs with system rights. **Be careful:** while it is on, another
program running under your Windows account, or anyone who controls your paired phone, could use
Duet to get administrator rights on this PC. Turn it on only on a PC you trust.

**Scrcpy over Wi-Fi:** An alternative way to show and control the phone that does not use Duet's
accessibility service. It needs Hands-free extras. For each mirror Duet switches Developer options,
USB debugging and wireless debugging on, and puts all three back as they were when the mirror ends.

**Before the first share** the phone shows a short "Before you share" page and asks you to agree.

## Hands-free extras

Optional. A one-time step with a USB cable (and USB debugging on the phone) from **Hands-free
extras** on the PC's Phone page removes the prompts on the phone:

- the screen and audio start without Android's sharing dialog;
- the PC can start the screen, audio and camera while the phone is in your pocket;
- Duet turns on its control service (Duet control) only while the PC shows the screen.

Afterwards you can unplug the cable and turn USB debugging off. Without the extras, you can still
turn on Duet control yourself under the phone's Accessibility settings if you turn Safe for banking
apps off.

## Extensions: Beacon

If you run [Beacon](https://github.com/Project-Graphite/beacon) on the PC, Duet's **Agents** page
can show Claude Code, Codex, Antigravity, GitHub Copilot and external agent sessions that Beacon
tracks. It shows session activity and task progress, lets you answer pending requests, and offers
prompting where Beacon supports it. Turn the extension on at the PC under **Settings › Extensions**.

**Be careful:** with it on, the paired phone can approve agent requests and send prompts, which is
as powerful as sitting at the PC.

| | |
| :---: | :---: |
| ![Settings on the PC, with the Beacon extension on](.images/windows-settings.png) | ![The Agents page on the phone, with a request to allow or deny](.images/android-agents.png) |

## Known limits

- The downloads are not code-signed yet (see above).
- **Clipboard, phone to PC:** while Safe for banking apps is on (the default), copying from the
  phone to the PC is manual: select text and choose **Copy to PC**, tap **Send clipboard**
  (notification, app or shortcut), share text to Duet, or copy in the mirror window while control is
  on. With Safe for banking apps off, Android still limits automatic reads to when you copy with
  Duet control on or open Duet.
- 120 fps for the screen and 60 fps for the camera depend on the phone.
- Apps that block Wi-Fi playback capture stay silent on the PC. Built-in mirroring keeps the
  phone awake until you stop sharing or lock the phone. With either scrcpy mode, use **Keep the
  phone display dark** on Screens to mirror while the phone is powered on with its display off.
  Left Alt+O darkens the display during the session.
- PC screen works only while the PC is unlocked, and cannot show or control administrator prompts,
  unless you turn on "Also at the lock screen and administrator prompts".
- PC sound plays only during a PC screen session, and not while the phone's audio is playing on
  the PC. Long sessions can have an occasional click.
- Away mode needs UPnP on the router or a manual port forward, a public address from your internet
  provider, and a home address that stays the same while you are away.
- Using the phone from the PC needs Duet control (the accessibility service), which requires
  Hands-free extras while Safe for banking apps is on, or scrcpy over Wi-Fi.
- Previews show pictures, video, audio, text and PDF. Video and audio play in the formats Windows
  can play. Duet asks before previewing anything over 300 MB.
- The camera needs Windows 11.
- Showing the phone's screen over USB needs USB debugging and a cable.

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
