# Architecture

Duet is two applications, Duet for Windows and Duet for Android, that discover each other by name, pair once and then exchange messages, files and media over direct, certificate-pinned TLS connections.

![Duet architecture: discovery by name on the Wi-Fi, then direct encrypted channels between the phone and the PC, with Bluetooth and Away mode as other routes](images/architecture.png)

## Components

| Component | Technology | Responsibility |
| :--- | :--- | :--- |
| Duet for Windows (`Duet.exe`) | C# on .NET Framework, WPF | UI, discovery, pairing, trust store, session, features, update checks |
| `DuetMedia.dll` | C++ | Capture, encode, decode and play audio and video; desktop capture for PC screen |
| `graphite_notifications.dll` | Rust | The pop-ups, from [the shared notifications module](https://github.com/Project-Graphite/modules/tree/main/notifications). `Core\Toasts.cs` calls it |
| `graphite_mods.dll` | Rust | Finds, gets, starts and talks to [mods](mods.md), from [the shared mods module](https://github.com/Project-Graphite/modules/tree/main/mods). `Features\Mods` calls it |
| `DuetCamera.dll` | C++ | Virtual camera registered with Windows 11 that shows the phone's camera |
| `DuetService.exe` (`DuetHost`) | C++ | Windows service, disabled unless the lock screen option is on |
| `DuetDesktopHost.exe` | C++ | Helper started by the service during a PC screen session to capture and inject input on secure desktops |
| `engine\` (scrcpy, adb) | Pinned scrcpy release | Phone screen over Wi-Fi or USB, app windows, hands-free extras |
| Duet for Android | Kotlin, Jetpack Compose | UI, link service, features, foreground services, widgets and tiles |
| Duet control | Android accessibility service | Input injection during a PC-controlled screen session |
| Relay (`relay/`) | Node.js, no packages | Optional server that joins the two devices' connections when they are on different networks |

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
| Away, through a relay | Both devices open a WebSocket to the relay the PC joined, and the relay joins them |
| Away, directly | The PC listens on TCP port 47824; the phone dials it. The only Away route without a relay, optional with one |

Away works only while **Connect over** is `Auto` and is switched on only at the PC. When both Away routes are possible, the phone gives the direct one a head start of 0.7 seconds and then tries both; the first that answers is used, and streams and transfers follow the session's route.

An Away connection starts with a 93-byte preface: a time, a random nonce and an HMAC-SHA256 under a key derived from the pairing token. The PC closes without answering on a bad tag, a time more than 120 seconds off or a nonce seen in the last five minutes, and limits unfinished and failed connections per source address. The usual pinned TLS session then starts, with the phone as TLS server. Pairing and discovery are refused on this route. Through a relay everything is the same, preface included, inside the joined connection.

### Relay

The relay speaks WebSocket at `wss://<host>/duet` and has one owner, who invites people. Each person has up to 10 devices, and a device can call only devices of the same person.

1. Every connection starts with a random challenge from the relay. The device signs it with its own P-256 key, together with the relay's host, the purpose (`join`, `listen` or `call`) and what it applies to, so a signature is useless anywhere else.
2. The PC joins with an invite link and keeps one connection open to `listen`. The key is made for that relay and sealed with DPAPI.
3. Over the paired session, the PC tells the phone the relay's host and its own device id in `awayEndpoints`. The phone makes a key for that relay in the Android Keystore and answers with `relayKey`, and the PC adds it to the same person with `addDevice`. The phone never needs an invite.
4. The phone opens a connection with `call`. The relay sends the PC a one-time ticket, and the PC opens a second connection with `answer`. The relay then passes bytes both ways and doesn't read them.
5. If the PC isn't listening, the phone's call waits on the relay on Wi-Fi. On a metered network the phone closes it and tries again later.

Every stream and transfer is a call of its own. The relay limits each person's speed and monthly data, sends a beat over listening lines every 45 seconds and over calling and joined lines every 90 to 95 seconds, and drops a line that doesn't answer. Invites work once, for a day, and are stored as hashes.

### Changing routes

The session is one lasting conversation that moves between routes. When the phone leaves or joins a network, the next route takes over and nothing restarts.

- Both sides number the messages they send and keep them, up to 4 MiB, until the other side confirms them with `received`. The connection that takes over says how many it received, and each side sends what the other is missing.
- A connection that drops without a goodbye is held for 30 seconds on the PC and 40 seconds on the phone. Both show **Switching networks…** after 2 seconds. A deliberate end is announced with `ending` and takes effect at once. The PC also ends the session at once when the phone closes its Wi-Fi connection, because that means its app was stopped. A phone that closes the connection because it lost Wi-Fi says `moving` first, so the PC waits for the next route.
- When the phone gets a local address while it is connected over another route, it sends `reachable`, and the PC connects over Wi-Fi before it lets go of the old route.
- Streams have an id. The PC opens a stream again with `rejoin`, asks for a complete picture and sets the bitrate for the new route. A stream that still waits for an answer on the phone moves the same way, so a permission dialog stays open.
- File transfers continue from the last byte that arrived.

A 2.16 or older app on either side doesn't offer this, and its session starts again on the new route.

### Saving mobile data

The phone sends `saver` when it uses Away over a metered network and **Save mobile data** is on. While it is on, `StreamLimits.Saving` replaces the Away limits on the PC, check-ins go from every 45 seconds to every 90 seconds, changes of mods, their views and their notices are sent at most every 3 seconds instead of every half second, and neither app sends pictures by itself (copied images, album art and app icons).

## Channels

| Channel | Carries |
| :--- | :--- |
| Session | Control messages, notifications, messages, calls, photos, clipboard and settings. One JSON message per line, at most 1 MiB per line |
| Transfer | Files in both directions |
| Streams | Phone screen, phone audio, PC sound, phone camera and PC screen. Packets are limited to 4 MiB |
| scrcpy | Phone screen over Wi-Fi or USB, and app windows over Wi-Fi, through the pinned scrcpy release and adb |
| Mods | Only on this PC, and only with a [mod](mods.md) that is on: standard input and output of the program it brings, or HTTP on a port of the same PC for an app that is already there. What the phone shows of them goes [over the session](mods-link.md) |

## Mods

What Duet doesn't do itself comes from [mods](mods.md). `Features\Mods` plugs `graphite_mods.dll` in:

- The library is opened on a thread of its own once Duet has started and is idle, so the start does not wait for it. Its events come to the UI thread, and everything else in Duet touches mods only there.
- Duet tells it what mods may read and do (the topics and acts in `App\Features.cs`), where mods from Duet 3.0 are, and in one place its limits (`ModsHost.cs`).
- The library decides what a mod may do. It checks each request against what the person agreed to, before Duet hears of it.
- Programs of mods end with Duet. Closing Duet, also for an update, waits at most 3 seconds for them.
- Duet's source names no mod, except in `ModsHandover.cs`, which keeps on what was on in 3.0.

## Data flow

1. The PC discovers the phone and opens the session connection to port 47821.
2. Feature messages flow over the session. A feature that needs media asks the other side to start a stream and opens a streaming channel.
3. Media is encoded on the source (H.264 video, AAC audio), sent in packets and decoded and rendered on the destination.
4. Files use the separate transfer service.

## Storage

See [Configuration](configuration.md) for the files on each device. Conversations, call history, the photo list and folder listings are held in memory only and are forgotten when Duet quits.

## Security model

- The phone answers only peers on private or link-local addresses, its own Bluetooth connections and, while Away mode is on, connections it dialled itself.
- The PC refuses an Away connection before TLS unless the preface is valid, also when a relay delivers it.
- The relay is not trusted. It can refuse or cut a connection and see how much data passes, but TLS and the pinned certificate run between the phone and the PC.
- PC screen control is off by default and bound to the current pairing. By default the PC uses no privileged service.
- With **Also at the lock screen and administrator prompts** on, `DuetService.exe` (SYSTEM) and `DuetDesktopHost.exe` are reachable only through local named pipes that refuse remote clients and accept only the installed `Duet.exe` running as the active console user. Pairing, the phone link and input rules still run in `Duet.exe`.

The full trust model and reporting process are in [SECURITY.md](https://github.com/Project-Graphite/duet/blob/main/SECURITY.md); data handling is in [PRIVACY.md](https://github.com/Project-Graphite/duet/blob/main/PRIVACY.md).
