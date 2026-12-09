# Architecture

Duet is two applications, Duet for Windows and Duet for Android, that discover each other by name, pair once and then exchange messages, files and media over direct, certificate-pinned TLS connections.

![Duet architecture: discovery by name on the Wi-Fi, then direct encrypted channels between the phone and the PC](images/architecture.png)

## Components

| Component | Technology | Responsibility |
| :--- | :--- | :--- |
| Duet for Windows (`Duet.exe`) | C# on .NET Framework, WPF | UI, discovery, pairing, trust store, session, features, update checks |
| `DuetMedia.dll` | C++ | Capture, encode, decode and play audio and video; desktop capture for PC screen |
| `DuetCamera.dll` | C++ | Virtual camera registered with Windows 11 that shows the phone's camera |
| `DuetService.exe` (`DuetHost`) | C++ | Windows service, disabled unless the lock screen option is on |
| `DuetDesktopHost.exe` | C++ | Helper started by the service during a PC screen session to capture and inject input on secure desktops |
| `engine\` (scrcpy, adb) | Pinned scrcpy release | Phone screen over Wi-Fi or USB, hands-free extras |
| Duet for Android | Kotlin, Jetpack Compose | UI, link service, features, foreground services, widgets and tiles |
| Duet control | Android accessibility service | Input injection during a PC-controlled screen session |

## Features

Each app is a core plus one folder per feature.

- Windows: `windows\src\Core`, `windows\src\Features\<Name>`, `windows\src\Ui`, `windows\src\App`. Features are listed in `windows\src\App\Features.cs`.
- Android: `core`, `feature\<name>` and `ui` under `android\app\src\main\java\com\projectgraphite\duet`. Features are listed in `DuetApp.kt`.
- A feature depends on the core only, never on another feature.
- A setting both apps show has one owner. On Windows a feature declares it with `PhoneLink.Share` (owned by the PC) or `PhoneLink.SharePhone` (owned by the phone); on Android with `toggle` or `pick`.

## Discovery

The PC sends a UDP `discover` message (protocol version, the PC's id and name) to the network's broadcast addresses on port 47820, repeated every three seconds while it looks. The phone answers with an `announce` message containing its device name, model, manufacturer, a random Duet id and its session port (47821). It answers only addresses on private or link-local networks. Phones paired with Windows over Bluetooth are announced to as well.

Discovery details are not encrypted. Everything after discovery is.

## Pairing and trust

1. The PC and the phone each commit to a random number before seeing the other's.
2. Both show a six-digit code derived from those numbers and the phone's certificate.
3. The person accepts only if the codes match.
4. The PC pins the phone's certificate fingerprint. The phone gives the PC a random 32-byte token and keeps only its SHA-256 hash.

Every later session, file transfer and stream is a TLS connection on which the PC checks the certificate and the phone checks the token.

## Routes

| Route | Description |
| :--- | :--- |
| Wi-Fi | Local network, found through discovery |
| Bluetooth | Over paired Bluetooth devices, using two Bluetooth service UUIDs (session and transfer) |
| Away | Direct over the internet. The PC listens on TCP port 47824; the phone dials it. Works only while **Connect over** is `Auto` and is switched on only at the PC |

An Away connection starts with a 93-byte preface: a time, a random nonce and an HMAC-SHA256 under a key derived from the pairing token. The PC closes without answering on a bad tag, a time more than 120 seconds off or a nonce seen in the last five minutes, and limits unfinished and failed connections per source address. The usual pinned TLS session then starts, with the phone as TLS server. Pairing and discovery are refused on this route. There is no relay.

## Channels

| Channel | Carries |
| :--- | :--- |
| Session | Control messages, notifications, messages, calls, photos, clipboard and settings. One JSON message per line, at most 1 MiB per line |
| Transfer | Files in both directions |
| Streams | Phone screen, phone audio, PC sound, phone camera and PC screen. Packets are limited to 4 MiB |
| scrcpy | Phone screen over Wi-Fi or USB through the pinned scrcpy release and adb |

## Data flow

1. The PC discovers the phone and opens the session connection to port 47821.
2. Feature messages flow over the session. A feature that needs media asks the other side to start a stream and opens a streaming channel.
3. Media is encoded on the source (H.264 video, AAC audio), sent in packets and decoded and rendered on the destination.
4. Files use the separate transfer service.

## Storage

See [Configuration](configuration.md) for the files on each device. Conversations, call history, the photo list and folder listings are held in memory only and are forgotten when Duet quits.

## Security model

- The phone answers only peers on private or link-local addresses, its own Bluetooth connections and, while Away mode is on, connections it dialled itself.
- The PC refuses an Away connection before TLS unless the preface is valid.
- PC screen control is off by default and bound to the current pairing. By default the PC uses no privileged service.
- With **Also at the lock screen and administrator prompts** on, `DuetService.exe` (SYSTEM) and `DuetDesktopHost.exe` are reachable only through local named pipes that refuse remote clients and accept only the installed `Duet.exe` running as the active console user. Pairing, the phone link and input rules still run in `Duet.exe`.

The full trust model and reporting process are in [SECURITY.md](https://github.com/Project-Graphite/duet/blob/main/SECURITY.md); data handling is in [PRIVACY.md](https://github.com/Project-Graphite/duet/blob/main/PRIVACY.md).
