# Duet

Duet puts your Android phone on your Windows PC: its screen, its audio, its camera, its
notifications and its files. It is two small apps, **Duet for Windows** (a tray app) and **Duet for
Android**, that find each other by name on your Wi-Fi or over Bluetooth, so the phone needs no
static IP and no cable.

Duet is meant for anyone with an Android phone and a Windows PC. Everything works with the
permissions any app asks for: no Developer options, no cable and no command line. An optional
one-time step with a USB cable, **Hands-free extras**, removes the taps and prompts on the phone.

| Overview on the PC | Showing the phone's screen | Hands-free extras on the PC |
| :---: | :---: | :---: |
| ![Duet for Windows connected over Wi-Fi, with a card for each feature: Screen, Audio, Camera, Files, Clipboard, Find my phone and Notifications](.images/windows-overview.png) | ![The Screen page of Duet for Windows while the phone's screen is shown, with control on and the list of mouse and keyboard shortcuts](.images/windows-screen.png) | ![The Hands-free extras page of Duet for Windows with all three extras on](.images/windows-hands-free-extras.png) |

| The phone app while the PC shows its screen | Finish setting up and Hands-free extras on the phone |
| :---: | :---: |
| ![Duet for Android connected over Wi-Fi, with Running now showing the screen on the PC and a Stop screen button](.images/android-connected.png) | ![Duet for Android listing unrestricted battery, Bluetooth and notification access under Finish setting up, followed by Hands-free extras](.images/android-setup-and-extras.png) |

| Feature | What it does |
| :--- | :--- |
| Screen | Shows the phone's screen in a window on the PC, over Wi-Fi. You can use the phone from it with mouse and keyboard once Duet's control service is on |
| Phone audio | Plays the phone's sound on the PC: uncompressed over Wi-Fi, or as ordinary Bluetooth audio |
| Phone as PC camera | The phone's back or front camera appears in Windows as **Duet (Windows Virtual Camera)**, for any app that uses a camera. Windows 11, over Wi-Fi |
| Notifications | Phone notifications appear as Windows notifications and in the Duet window |
| Files | Share files from the phone to the PC (`Downloads\Duet`), or drop files on the Duet window to send them to the phone (`Downloads/Duet`) |
| Clipboard | Send text from the phone's share sheet or the app to the PC clipboard, and the PC clipboard to the phone |
| Find my phone | Rings the phone at alarm volume until you stop it on either side |
| Found by name | The PC finds the phone and shows its name, model and battery, and the two reconnect by themselves after a one-time pairing |
| Wi-Fi or Bluetooth | Uses Wi-Fi when both are on the same network and falls back to Bluetooth when they are not, or sticks to the one you choose |
| Disconnect anytime | Disconnect from the PC or the phone; Duet stays disconnected until you press Connect on either side |
| Start from either side | Start or stop the screen and audio from the PC, or from the phone app and the quick-settings tile (audio); stop them from the Duet notification |
| Auto stop | The screen, audio and USB mirroring stop when the PC locks or sleeps (optional) and when the phone goes out of reach |
| USB mirroring | The older mirror with sound over a USB cable, for phones with USB debugging on |

## Wi-Fi or Bluetooth

| | Over Wi-Fi | Over Bluetooth |
| :--- | :--- | :--- |
| Needs | Both on the same network | The phone paired with the PC in Windows Bluetooth settings |
| Notifications, clipboard, ringing, battery | Yes | Yes |
| Files | Fast | Slow; fine for photos and documents |
| Audio | Uncompressed (Android 10 or later) | Bluetooth audio, compressed |
| Screen | Yes | No; USB mirroring works over a cable |
| Camera | Yes (Windows 11) | No |

A phone you paired over one works over the other; there is nothing to pair twice in Duet.

## Requirements

- Windows 10 or 11, 64-bit. .NET Framework 4.8 is built in. Bluetooth audio needs Windows 10
  version 2004 or later. Using the phone as a camera needs Windows 11 (build 22000 or later).
- Android 8 or later. Audio over Wi-Fi needs Android 10 or later.
- Either both on the same Wi-Fi network, or Bluetooth on both and the phone paired with the PC. The
  screen and the camera need the same Wi-Fi network.
- Hands-free extras and USB mirroring need a USB cable and USB debugging, which is in Developer
  options on the phone. Nothing else does.

## Install

**Windows:** download `Duet-Setup-x.y.z.exe` from the
[latest release](https://github.com/Project-Graphite/duet/releases/latest) and run it. Windows asks
once for administrator permission. Setup installs Duet for everyone on the PC into
`C:\Program Files\Duet`, adds a Start menu entry, adds the Duet camera on Windows 11, and can start
Duet when you sign in. If an earlier Duet is installed for your account only (in
`%LOCALAPPDATA%\Programs\Duet`), setup removes it and keeps your pairing, your settings and whether
Duet starts when you sign in. Setup closes Duet while it installs; if Duet is still running for
another account on the PC, or an app is using the Duet camera, it asks you to close them. The setup
is not code-signed, so SmartScreen may ask you to confirm.

**Android:** open the same release on the phone, download `Duet-x.y.z.apk` and install it (allow
installs from your browser when asked). Open Duet. Until it is paired, the app shows the pairing
steps, with an **Allow** button for Nearby devices if it is missing. Once paired, **What you can
do** has a card for each feature, and **Finish setting up** lists what is still missing, such as
notifications, unrestricted battery, Bluetooth and notification access. The camera and audio
permissions are asked for the first time the PC needs them. The app has a dark look only.

Duet is not on Google Play yet. Because it uses notification access, Google Play Protect blocks
installing it from a browser in some regions.

## Phone permissions

| Permission | What Duet uses it for |
| :--- | :--- |
| Nearby devices | Letting the PC find the phone on Wi-Fi and connect over Bluetooth |
| Notifications | The connection status, pairing requests, requests to start the screen, audio or camera, and received files |
| Unrestricted battery | Staying reachable while the screen is off. On Samsung this is Settings › Apps › Duet › Battery › Unrestricted |
| Camera | Using the phone as a camera for the PC |
| Audio (record audio) | Playing the phone's sound on the PC over Wi-Fi. Android counts capturing what other apps play as recording |
| Notification access | Showing phone notifications on the PC |
| Storage (Android 9 and older) | Saving files from the PC to `Downloads/Duet` |
| Screen sharing | Android asks each time the screen or audio starts, unless Hands-free extras are on |
| Display over other apps | Optional. Lets the PC start the screen, audio and camera without a tap on the phone. Allow it with **Allow in settings** under Hands-free extras in the phone app, or let the PC's setup turn it on |
| Accessibility (Duet control) | Optional. Lets you use the phone from the PC; see below |

Duet also holds permissions that Android grants at install: network access and Wi-Fi state,
keeping Wi-Fi and Ethernet networks without internet access in use, receiving broadcast discovery,
a foreground service for the connection, the camera and screen sharing, starting after the phone
restarts, and keeping Wi-Fi and the phone awake.

**Duet control** is the accessibility service that lets the PC use the phone. It can tap, swipe and
scroll, press Back, Home, Recent apps, open the notifications, lock and wake the screen, and type
into the field you tapped. It acts only on what the PC sends while the PC shows the phone's screen.
You can turn it on by hand under Settings › Accessibility, which the app's **Accessibility
settings** button opens; it then runs until you turn it off in the same place. With Hands-free
extras you leave it off: Duet switches it on when the PC starts showing the screen with control,
and off when it stops.

## First connection

1. Open Duet on the PC and on the phone. The PC lists the phone under **Phones nearby**. Phones on
   the same Wi-Fi appear by themselves; a phone you paired with this PC in Windows Bluetooth
   settings appears over Bluetooth.
2. Choose **Pair**. Both screens show the same six-digit code; tap **Pair** on the phone.

That is all. Over Bluetooth, audio plays as Bluetooth audio; on the same Wi-Fi, the screen, audio
and camera work straight away.

Duet no longer uses wireless debugging. One exception helps phones that were set up for streaming
with Duet 1.0 or 1.1 on this PC: if the phone app still holds the permission it got from that
setup, Duet switches wireless debugging on once, by itself, to turn on two of the Hands-free
extras, then switches it off again.

## Using it

- **PC window:** opens from the tray icon. The header shows the phone, how it is connected and its
  battery, with Disconnect or Connect. **Overview** shows every feature with its main action; each
  feature has its own page (Screen, Audio, Camera, USB mirroring, Files, Notifications, Hands-free
  extras), and **Settings** holds the rest. Drop files on the window to send them to the phone.
- **Tray menu:** Show screen, Play audio, Mirror over USB, Send files, Send clipboard, Ring phone,
  and Disconnect or Connect, without opening the window. The icon gets a green dot while something
  is running.
- **Phone app:** the PC it is connected to, with Disconnect or Connect; **Running now** with a Stop
  button for each thing running; **What you can do** with Show screen on PC, Play audio on PC, Send
  clipboard to PC and each feature's settings; Finish setting up; Hands-free extras; and **This
  phone** with Stay available and the paired PCs. When the PC is waiting for a tap or for Android's
  sharing dialog, a **Waiting for you** card appears at the top. The Duet notification says what is
  running and has a Stop button for each, plus Disconnect or Connect.
- **Quick-settings tile:** add **PC audio** to the phone's quick settings to start and stop audio in
  one tap.
- **Share sheet:** choose **Send to PC** from any app to send files or text.

## Screen

Choose **Show screen** on the PC, or **Show screen on PC** on the phone. The phone's screen opens in
a window on the PC, up to 1920 pixels on its longest side and up to 60 frames per second. It turns
with the phone.

Without Hands-free extras the phone asks first: if Duet is not open on the phone, tap its
notification, then start sharing in Android's dialog. The PC shows a Windows notification when the
phone is waiting for you, and the phone waits 60 seconds. If Android stops the sharing, the window
closes.

With Duet control on (see Phone permissions), use the phone from the window:

| On the PC | On the phone |
| :--- | :--- |
| Click, drag | Tap, swipe |
| Wheel | Scroll |
| Right-click, Ctrl+B | Back |
| Middle-click, Ctrl+H | Home |
| Ctrl+R | Recent apps |
| Ctrl+N | Notifications |
| Ctrl+L | Lock |
| Ctrl+P | Wake |
| Typing, Enter, Backspace, Delete, Tab, Esc, arrow keys | Typed into the field you tapped |
| F11 | Full screen (on the PC) |

The window's title lists the same keys. Typing and the editing keys work fully from Android 13; on
older phones you can type text and use Backspace, and Enter from Android 11.

## Audio

Choose **Play audio** on the PC, **Play audio on PC** on the phone, or the quick-settings tile.

- **Over Wi-Fi** (Android 10 or later) the PC plays the phone's sound uncompressed. The phone asks
  the same way as for the screen, and the first time it also asks for permission to record audio.
  The phone goes silent while the PC plays and gets its volume back afterwards; its setting
  **Silence this phone while your PC plays** turns that off.
- **Over Bluetooth**, chosen under **Play audio over** on the Audio page or used whenever the phone
  is connected over Bluetooth, the PC becomes the phone's Bluetooth speaker: the phone's media
  volume controls it, and it takes the sound from earbuds connected to the phone. Nothing to allow
  on the phone.

## Phone as PC camera

On Windows 11, while Duet runs, Windows lists a camera named **Duet (Windows Virtual Camera)**.
Choose it in any app that uses a camera, as you would a webcam. Use it in one app at a time.

- **Starting:** opening the camera in an app starts the phone's camera; there is nothing to press
  on the PC. The phone has to be connected over Wi-Fi. Apps get 1280x720 or 1920x1080 at 30 frames
  per second.
- **On the phone:** when Android lets Duet use the camera straight away, for example while Duet is
  open, the camera starts with no tap. Otherwise the phone shows a notification asking you to tap
  it, or to open Duet; the PC shows a Windows notification too. The first time, if the camera is not
  allowed yet, the notification opens Duet, which asks for it. The phone waits 60 seconds for you;
  while the app on the PC keeps the camera open, Duet then asks again.
- **While it runs:** the Duet notification on the phone says the PC is using the camera and has a
  Stop button; the phone app has one too. The picture stays upright: held upright, the phone gives
  a narrow picture with black bars at the sides, so turn it sideways to fill the frame. The front
  camera's picture is mirrored.
- **Back or front:** choose under **Which camera** (Back by default) on the Camera page. It switches
  while the camera runs.
- **Stopping:** the phone's camera stops about 5 seconds after the last app on the PC closes the
  camera. Stop on the phone stops it at once, but while an app on the PC still has the camera open,
  Duet asks the phone again after a few seconds.
- **Turning it off:** switch off **Offer your phone as a camera** (on by default) on the Camera
  page. Duet then removes the camera from Windows.

The Camera page says what the camera is doing and why it is waiting. Only one account signed in to
the PC can use the Duet camera at a time.

## Hands-free extras

Optional, and set up once per phone from the **Hands-free extras** page on the PC:

1. On the phone, turn on Developer options (Settings › About phone, tap Build number seven times;
   on Samsung, Settings › About phone › Software information) and then USB debugging.
2. Connect the phone to the PC with a USB cable and allow USB debugging for this PC on the phone.
3. Choose **Set up** on the PC.

Duet then gives its phone app three permissions that Android keeps from normal apps:

| Extra | What it changes |
| :--- | :--- |
| No prompt on the phone | The screen and audio start without Android's sharing dialog |
| Start from your PC anytime | The screen, audio and camera start without a tap on the phone |
| Control from your PC | Duet switches Duet control on only while the PC shows the screen, so you never turn it on by hand |

Afterwards you can unplug the cable and turn USB debugging off again; the extras stay. Both apps
show which of the three are on. If one is lost later, for example after an update, the phone app
marks it **Turned off**, and Duet on the PC tells you which and offers the setup again.

## USB mirroring

The **USB mirroring** page runs the mirror Duet 1.1 used, a bundled
[scrcpy](https://github.com/Genymobile/scrcpy) 5.0.1, over a USB cable. It needs USB debugging on
the phone, mirrors with sound, takes raw mouse and keyboard input and can turn the phone's screen
off while it runs. It works without Wi-Fi.

## Known limits

- Apps that do not allow their audio to be captured stay silent on the PC over Wi-Fi.
- The phone's screen stays on while the PC shows it. Only USB mirroring can turn it off.
- Using the phone from the PC needs Duet control, the accessibility service, turned on by hand or
  through Hands-free extras.
- Without Hands-free extras the phone asks for a tap and Android's sharing dialog each time the
  screen or audio starts.
- The screen and the camera need Wi-Fi. Audio over Wi-Fi needs Android 10; older phones play over
  Bluetooth.

## Settings (PC)

| Setting | Page | Default |
| :--- | :--- | :--- |
| Connect over | Settings | Auto (Auto, Wi-Fi, Bluetooth) |
| Stop streaming when this PC locks or sleeps | Settings | On |
| Start Duet when I sign in | Settings | Chosen at install |
| Play audio over | Audio | Wi-Fi (Wi-Fi, Bluetooth) |
| Offer your phone as a camera | Camera | On |
| Which camera | Camera | Back (Back, Front) |
| Show phone notifications on this PC | Notifications | On |
| Picture quality | USB mirroring | 16 Mbps (8, 16, 24) |
| Frame rate | USB mirroring | Phone max (60, 120, Phone max) |
| Resolution | USB mirroring | Full (Full, 1920, 1280) |
| Audio delay | USB mirroring | 100 ms (50, 100, 200) |
| Turn the phone screen off while mirroring | USB mirroring | On |

## How it works

- On Wi-Fi the PC broadcasts a discovery request on UDP port 47820; the phone answers with its name
  and the port of its TLS server (47821). Over Bluetooth the PC asks the phones Windows has paired
  the same question on Duet's Bluetooth service.
- Pairing shows a code derived from the phone's certificate and from random numbers both sides
  commit to in advance, so nobody else in range can step in. The phone then gives the PC a token,
  and the PC pins the phone's certificate. Both transports carry the same TLS session.
- The screen, audio over Wi-Fi and the camera are streams Duet sends itself, each over its own TLS
  connection: H.264 video for the screen and the camera, uncompressed sound for audio. The phone
  uses Android's screen capture for the screen and audio, and the PC decodes and plays them with
  `DuetMedia.dll`.
- The camera is registered with Windows through `DuetMedia.dll`; the Windows camera service loads
  `DuetCamera.dll`, which receives the video from Duet, decodes it and hands the frames to the app.
- Audio over Bluetooth uses the Bluetooth audio built into Windows and Android: the PC acts as a
  speaker for the phone.
- USB mirroring runs the bundled scrcpy through Duet's own adb.
- [docs/protocol.md](docs/protocol.md) describes every message.

## Privacy

Everything stays between your phone and your PC; neither app talks to any server. Sessions and file
transfers are encrypted with TLS on both Wi-Fi and Bluetooth, and so are the screen, audio and
camera streams, which run on Wi-Fi only.

| Place | Contents |
| :--- | :--- |
| `C:\Program Files\Duet` | `Duet.exe`, `DuetMedia.dll`, `engine\` (scrcpy and adb) and, on Windows 11, `camera\DuetCamera.dll`, the camera that Windows' camera service loads |
| `%LOCALAPPDATA%\Duet` | Per account: `settings.json`, `trust.json` (the paired phone and its token, encrypted with Windows DPAPI), `logs\` |
| `Downloads\Duet` | Files received from the phone |
| Startup folder, `Duet.lnk` | Only while Start Duet when I sign in is on |
| Phone app storage | The paired PCs (token hashes only), settings and the TLS key in Android Keystore |

## Uninstall

- Windows: Settings › Apps › Installed apps › Duet › Uninstall, with administrator permission. The
  uninstaller closes Duet; if Duet is still running for another account, or an app is using the
  Duet camera, it asks you to close them. Each account's pairing and settings stay in its
  `%LOCALAPPDATA%\Duet`; delete that folder to remove them.
- Android: uninstall Duet like any app.

## Build

- Windows: `windows\build.ps1` builds `windows\bin`: `Duet.exe`, `DuetMedia.dll`,
  `camera\DuetCamera.dll` and the pinned scrcpy release in `engine\`, which it downloads. It needs
  Visual Studio Build Tools with the MSBuild component and the MSVC C++ x64 tools, and a Windows SDK
  that has `mfvirtualcamera.h` (the Windows 11 SDK). `-Setup` also builds
  `dist\Duet-Setup-X.Y.Z.exe` with Inno Setup 6.
- The native components are built by `windows\native\build.ps1`, which `windows\build.ps1` runs.
  Run it alone to build `windows\native\bin`: `DuetCamera.dll`, `DuetMedia.dll` and the test tools
  `DuetFeed.exe`, `DuetCameraClient.exe` and `DuetLatency.exe`. `windows\build.ps1 -SkipNative`
  skips that step and takes the two DLLs already in `windows\native\bin`.
- The camera needs `DuetCamera.dll` registered for the whole machine, which the installer does.
- Android: `android\gradlew.bat assembleDebug`, with JDK 17 or later and the Android SDK.
- Pushing a `vX.Y.Z` tag builds both and publishes a release with `Duet-Setup-X.Y.Z.exe` and
  `Duet-X.Y.Z.apk`.

## Source layout

Each app is a core plus one folder per feature. A feature uses the core and never another feature,
and each app lists its features in one place.

Duet for Windows, in `windows`:

- `src\App`: start-up, the tray, the sign-in shortcut and the feature list, `Features.cs`.
- `src\Core`: settings, pairing trust, discovery, Bluetooth, TLS, the session and link to the
  phone, stream channels, the phone's grants, Duet's adb and the interop with `DuetMedia.dll`.
- `src\Features\<Name>`: Audio, Battery, Camera, Clipboard, Files, Notifications, Ring, Scrcpy (USB
  mirroring), Screen and Setup (Hands-free extras). Each contributes its page (`<Name>View.cs`), its
  Overview card and its tray items through the contract in `src\Core\Feature.cs`.
- `src\Ui`: the window, the Overview, pairing and Settings pages, and the theme.
- `native`: the C++ components, in `camera` (`DuetCamera.dll`), `media` (`DuetMedia.dll`),
  `shared` and `tools`.
- `installer`: the Inno Setup script.

Duet for Android, in `android\app\src\main\java\com\projectgraphite\duet`:

- `core`: the TLS server, sessions, pairing, the Bluetooth bridge, streams (`link`), the protocol
  messages (`protocol`), the shared screen capture (`capture`), the video encoder (`media`), the
  grant checks, the service, and `Home.kt`, the shapes (card, waiting card, setup need, extra)
  through which each feature puts itself on the home screen.
- `feature\<name>`: audio, battery, camera, clipboard, control, files, grants, notifications, ring
  and screen.
- `ui`: the home screen, which lays out what the features contribute, and the theme.
- `link`: the notification listener and the quick-settings tile. They keep their old package
  because Android ties the granted notification access and the placed tile to the class name.
- `DuetApp.kt`: the feature list.

## End-to-end tests

`tests\e2e\run.ps1` compiles the Windows sources with the harness into a test driver and runs it
with its own data folder, never `%LOCALAPPDATA%\Duet`. On its own it runs against a fake phone and
needs no phone or emulator. Its default scenarios are `startup`, `discovery`, `ui-unpaired`,
`settings-compat`, `fake-bad-nonce`, `fake-pair`, `ui-bindings`, `fake-stream`, `fake-screen`,
`fake-audio`, `fake-grants`, `fake-malformed` and `shutdown`. The screen and audio scenarios use
`DuetMedia.dll` from `windows\native\bin`, so build the native components first.

`tests\e2e\run.ps1 -Phone` runs the real Windows code against the real phone app in an Android
emulator (`emulator-5554` unless you pass `-Serial`). Install the debug APK on the emulator first
(`android\gradlew.bat assembleDebug`, then `adb install`). The run clears the app's data on the
emulator, forwards the emulator's ports for the session and discovery, and saves the phone's log
(logcat tag `Duet`, where the app records why each session and stream ended). Its default
scenarios are listed in `run.ps1`.

`-Scenarios` runs only the scenarios you name, `-Keep` keeps the work folder `%TEMP%\duet-e2e`, and
`-Renders <folder>` saves pictures of the window there. The scenarios that use the Windows camera,
`fake-camera` and `phone-windows-camera`, are not in the default lists; they need
`windows\native\bin` built and the Duet camera registered on the PC, and skip when it is not.

## Licence

MIT. Duet for Windows ships scrcpy and its components under their own licences; see
[NOTICE](NOTICE).
