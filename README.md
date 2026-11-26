# Duet

Duet puts your Android phone on your Windows PC: its audio, its screen, its camera, its
notifications and its files. It is two small apps, **Duet for Windows** (a tray app) and **Duet for
Android**, that find each other by name on your Wi-Fi or over Bluetooth, so the phone needs no
static IP and no cable.

| Connected over Wi-Fi | Playing audio over Bluetooth | Pairing a phone |
| :---: | :---: | :---: |
| ![Duet for Windows connected to a phone over Wi-Fi, showing the stream buttons, phone actions and mirrored notifications](.images/home-wifi.png) | ![Duet for Windows connected over Bluetooth and playing the phone's audio](.images/home-bluetooth.png) | ![Duet for Windows listing one phone found on Wi-Fi and one over Bluetooth, each with a Pair button](.images/pair.png) |

| Feature | What it does |
| :--- | :--- |
| Phone audio | Plays the phone's sound on the PC while the phone itself stays silent: uncompressed over Wi-Fi or USB, or as ordinary Bluetooth audio with nothing to set up |
| Screen mirroring | Shows the phone in a window you control with mouse and keyboard, with sound, over Wi-Fi or a USB cable |
| Phone as PC camera | The phone's back or front camera appears in Windows as **Duet (Windows Virtual Camera)**, for any app that uses a camera. Windows 11, over Wi-Fi |
| Found by name | The PC finds the phone and shows its name, model and battery, and the two reconnect by themselves after a one-time pairing |
| Wi-Fi or Bluetooth | Uses Wi-Fi when both are on the same network and falls back to Bluetooth when they are not, or sticks to the one you choose |
| Disconnect anytime | Disconnect from the PC or the phone; Duet stays disconnected until you press Connect on either side |
| Notifications | Phone notifications appear as Windows notifications and in the Duet window |
| Files | Share files from the phone to the PC (`Downloads\Duet`), or drop files on the Duet window to send them to the phone (`Downloads/Duet`) |
| Clipboard | Send text from the phone's share sheet or the app to the PC clipboard, and the PC clipboard to the phone |
| Ring phone | Rings the phone at alarm volume until you stop it on either side |
| Phone-side control | Start or stop PC audio from the app, a quick-settings tile or the streaming notification |
| Auto stop | Streaming stops when the PC locks or sleeps (optional) and when the phone goes out of reach |

## Wi-Fi or Bluetooth

| | Over Wi-Fi | Over Bluetooth |
| :--- | :--- | :--- |
| Needs | Both on the same network | The phone paired with the PC in Windows Bluetooth settings |
| Notifications, clipboard, ring, battery | Yes | Yes |
| Files | Fast | Slow; fine for photos and documents |
| Audio | Uncompressed, after a one-time setup with Developer options | Bluetooth audio, no setup, compressed |
| Screen mirroring | Yes, after the same one-time setup | No; plug in a USB cable to mirror |
| Camera | Yes, no setup | No |

A phone you paired over one works over the other; there is nothing to pair twice in Duet.

## Requirements

- Windows 10 or 11, 64-bit. .NET Framework 4.8 is built in. Bluetooth audio needs Windows 10
  version 2004 or later. Using the phone as a camera needs Windows 11 (build 22000 or later).
- Android 8 or later. Audio and screen over Wi-Fi need Android 11 or later with Developer options.
- Either both on the same Wi-Fi network, or Bluetooth on both and the phone paired with the PC.
  The camera needs the same Wi-Fi network.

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
installs from your browser when asked). Open Duet and work through its checklist:

1. Allow Nearby devices, so your PC can find the phone on Wi-Fi and connect over Bluetooth.
2. Allow notifications. Duet uses them for its connection status, pairing requests, camera requests
   and received files.
3. Set battery use to unrestricted, so Duet stays reachable while the screen is off. On Samsung
   this is Settings › Apps › Duet › Battery › Unrestricted.
4. Allow the camera if you want to use the phone as a camera for the PC. If you skip it, the phone
   asks the first time the PC wants the camera.
5. Allow notification access if you want phone notifications on the PC.

Duet is not on Google Play yet. Because it uses notification access, Google Play Protect blocks
installing it from a browser in some regions.

## Phone permissions

| Permission | What Duet uses it for |
| :--- | :--- |
| Nearby devices | Letting the PC find the phone on Wi-Fi and connect over Bluetooth |
| Notifications | The connection status, pairing requests, camera requests and received files |
| Unrestricted battery | Staying reachable while the screen is off |
| Camera | Using the phone as a camera for the PC |
| Notification access | Showing phone notifications on the PC |
| Storage (Android 9 and older) | Saving files from the PC to `Downloads/Duet` |
| Display over other apps | Not asked for. If you allow it in Android settings, the camera can start without a tap while Duet is in the background |

Duet also holds permissions that Android grants at install: network access and Wi-Fi state,
keeping Wi-Fi and Ethernet networks without internet access in use, receiving broadcast discovery,
a foreground service for the connection and for the camera, starting after the phone restarts, and
keeping Wi-Fi and the phone awake. Streaming setup grants `WRITE_SECURE_SETTINGS` over
adb so Duet can switch wireless debugging on by itself.

## First connection

1. Open Duet on the PC and on the phone. The PC lists the phone under **Phones nearby**. Phones on
   the same Wi-Fi appear by themselves; a phone you paired with this PC in Windows Bluetooth
   settings appears over Bluetooth.
2. Choose **Pair**. Both screens show the same six-digit code; tap **Pair** on the phone.

That is all Bluetooth needs: audio plays as Bluetooth audio straight away.

For uncompressed audio and screen mirroring over Wi-Fi, choose **Set up streaming** on the PC once.
Duet streams through Android's wireless debugging, and the setup view ticks off each step as you do
it on the phone: turn on Developer options (Samsung: Settings › About phone › Software information,
tap Build number seven times), turn on Developer options › **Wireless debugging**, tap **Pair
device with pairing code**, and type the six-digit code into Duet.

Setup is needed once per PC. Duet then gives its phone app permission to switch wireless debugging
back on by itself, so streaming starts with one click from then on. If the phone already accepts
adb on port 5555 (`adb tcpip 5555`), Duet uses that and setup takes one click. With a USB cable and
USB debugging allowed, Duet streams through the cable and needs no setup at all.

During setup, Windows may ask whether `adb.exe` may use the network. Allow it on private networks.

The camera needs none of this setup.

## Using it

- **PC window:** opens from the tray icon. Shows the phone, its battery, how it is connected,
  Disconnect or Connect, the Audio and Screen buttons, the Camera panel, Ring, Send clipboard, Send
  files, and the last 30 notifications. Drop files on it to send them to the phone.
- **Tray menu:** the same actions without opening the window. The icon gets a green dot while
  streaming.
- **Phone app:** connection status, Play audio, Mirror screen, Stop streaming, Stop camera while
  the PC uses the camera, Send clipboard to PC, and Disconnect or Connect. The Duet notification
  has Disconnect or Connect too.
- **Quick-settings tile:** add **PC audio** to the phone's quick settings to start and stop audio in
  one tap.
- **Share sheet:** choose **Send to PC** from any app to send files or text.

While audio plays over Bluetooth, the PC is the phone's Bluetooth speaker: the phone's media volume
controls it, and it takes the sound from earbuds connected to the phone.

## Phone as PC camera

On Windows 11, while Duet runs, Windows lists a camera named **Duet (Windows Virtual Camera)**.
Choose it in any app that uses a camera, as you would a webcam. Use it in one app at a time.

- **Starting:** opening the camera in an app starts the phone's camera; there is nothing to press
  on the PC. The phone has to be connected over Wi-Fi. Apps get 1280x720 or 1920x1080 at 30 frames
  per second.
- **On the phone:** when Android lets Duet use the camera straight away, for example while Duet is
  open, the camera starts with no tap. Otherwise the phone shows a notification, **Your PC wants to
  use the camera**: tap it, or open Duet. The PC shows a Windows notification asking you to do so.
  The first time, if the camera is not allowed yet, the notification reads **Allow the camera for
  your PC** and opens Duet, which asks for it. The phone waits 60 seconds for you; while the app on
  the PC keeps the camera open, Duet then asks again.
- **While it runs:** the Duet notification on the phone reads **Camera on** and the PC's name, with
  a **Stop camera** button; the phone app has one too. The picture stays upright: held upright, the
  phone gives a narrow picture with black bars at the sides, so turn it sideways to fill the frame.
  The front camera's picture is mirrored.
- **Back or front:** choose **Phone camera** (Back by default) in the Camera panel of the PC window.
  It switches while the camera runs.
- **Stopping:** the phone's camera stops about 5 seconds after the last app on the PC closes the
  camera. **Stop camera** on the phone stops it at once, but while an app on the PC still has the
  camera open, Duet asks the phone again after a few seconds.
- **Turning it off:** switch off **Use the phone as this PC's camera** (on by default) in the Camera
  panel. Duet then removes the camera from Windows.

The Camera panel says what the camera is doing and why it is waiting. Over Bluetooth it explains
that the camera needs Wi-Fi. Only one account signed in to the PC can use the Duet camera at a
time.

## Settings (PC)

| Setting | Default |
| :--- | :--- |
| Start Duet when I sign in | Chosen at install |
| Stop streaming when this PC locks or sleeps | On |
| Show phone notifications | On |
| Connect over | Auto (Auto, Wi-Fi, Bluetooth) |
| Screen quality | 16 Mbps (8, 16, 24) |
| Frame rate | Phone max (60, 120, Phone max) |
| Resolution | Full (Full, 1920, 1280) |
| Turn the phone screen off while mirroring | On |
| Play audio over | Wi-Fi or USB (Wi-Fi or USB, Bluetooth) |
| Audio delay | 100 ms (50, 100, 200), for audio over Wi-Fi or USB |

## How it works

- On Wi-Fi the PC broadcasts a discovery request on UDP port 47820; the phone answers with its name
  and the port of its TLS server (47821). Over Bluetooth the PC asks the phones Windows has paired
  the same question on Duet's Bluetooth service.
- Pairing shows a code derived from the phone's certificate and from random numbers both sides
  commit to in advance, so nobody else in range can step in. The phone then gives the PC a token,
  and the PC pins the phone's certificate. Both transports carry the same TLS session.
- Audio and screen over Wi-Fi or USB are streamed by a bundled
  [scrcpy](https://github.com/Genymobile/scrcpy) 5.0.1 through adb, with uncompressed audio.
- Audio over Bluetooth uses the Bluetooth audio built into Windows and Android: the PC acts as a
  speaker for the phone.
- The camera needs no adb. The phone encodes its camera as H.264 and sends it to the PC over its
  own TLS connection. Duet for Windows registers the virtual camera through `DuetMedia.dll`; the
  Windows camera service loads `DuetCamera.dll`, which receives the video from Duet, decodes it and
  hands the frames to the app.
- [docs/protocol.md](docs/protocol.md) describes every message.

## Privacy

Everything stays between your phone and your PC; neither app talks to any server. Sessions and file
transfers are encrypted with TLS on both Wi-Fi and Bluetooth, and so is the camera, which runs on
Wi-Fi only.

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
  `DuetFeed.exe`, `DuetCameraClient.exe` and `DuetLatency.exe`.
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
  phone, stream channels and the interop with `DuetMedia.dll`.
- `src\Features\<Name>`: Battery, Camera, Clipboard, Files, Notifications, Ring, and Streaming
  (scrcpy, its adb setup and Bluetooth audio).
- `src\Ui`: the window and its theme.
- `native`: the C++ components, in `camera` (`DuetCamera.dll`), `media` (`DuetMedia.dll`),
  `shared` and `tools`.
- `installer`: the Inno Setup script.

Duet for Android, in `android\app\src\main\java\com\projectgraphite\duet`:

- `core`: the TLS server, sessions, pairing, the Bluetooth bridge, streams, the protocol messages
  and the service.
- `feature\<name>`: battery, camera, clipboard, files, notifications, ring, streaming and
  wirelessdebugging.
- `ui`: the app's screens and theme.
- `link`: the notification listener and the quick-settings tile. They keep their old package
  because Android ties the granted notification access and the placed tile to the class name.
- `DuetApp.kt`: the feature list.

## End-to-end tests

`tests\e2e\run.ps1` compiles the Windows sources with the harness into a test driver and runs it
with its own data folder, never `%LOCALAPPDATA%\Duet`. On its own it runs against a fake phone and
needs no phone or emulator.

`tests\e2e\run.ps1 -Phone` runs the real Windows code against the real phone app in an Android
emulator (`emulator-5554` unless you pass `-Serial`). Install the debug APK on the emulator first
(`android\gradlew.bat assembleDebug`, then `adb install`). The run clears the app's data on the
emulator, forwards the emulator's ports for the session and discovery, and saves the phone's log
(logcat tag `Duet`, where the app records why each session and stream ended).

`-Scenarios` runs only the scenarios you name, and `-Keep` keeps the work folder
`%TEMP%\duet-e2e`. The scenarios that use the Windows camera, `fake-camera` and
`phone-windows-camera`, are not in the default lists; they need `windows\native\bin` built and the
Duet camera registered on the PC, and skip when it is not.

## Licence

MIT. Duet for Windows ships scrcpy and its components under their own licences; see
[NOTICE](NOTICE).
