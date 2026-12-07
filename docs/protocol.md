# Duet protocol, version 1

Duet for Windows (the PC) and Duet for Android (the phone) connect directly over Wi-Fi, Bluetooth or
the internet. The phone is the TLS server on every route. Every message inside TLS is one UTF-8 JSON object on one line,
ended by `\n`, at most 1 MiB. Every object has a `t` field naming its type. Unknown types are
ignored and unknown fields are ignored, so either side can add messages later without breaking the
other. The one exception to JSON lines is a stream, which switches to binary packets once it is
ready (see Streams).

## Transports

| Where | Transport | Side that listens |
| :--- | :--- | :--- |
| UDP port 47820 | Discovery on Wi-Fi | phone |
| TCP port 47821 | TLS: sessions, file transfers and streams (another port if 47821 is taken; the `announce` says which) | phone |
| Bluetooth RFCOMM service `6104c8e9-42e7-47b0-a275-6fc77d30f7b7` ("Duet") | TLS: sessions and discovery | phone |
| Bluetooth RFCOMM service `e9d451b0-46f1-4b20-a9a5-316f9f554f27` ("Duet transfer") | TLS: file transfers | phone |
| TCP port 47824 | Away preface, then pinned TLS for a session, stream or transfer | PC |

A Bluetooth connection carries exactly the bytes a TCP connection would: the TLS handshake first,
then JSON lines. The phone pipes every RFCOMM connection it accepts into its own TLS server on
`127.0.0.1`, so the certificate, the pairing and the token are the same on both transports, and a
phone paired over one works over the other. The phone accepts a loopback peer only when it is one
of its own Bluetooth or Away pipes, and records the route accordingly. When the phone's side
of a pipe ends first, the phone keeps the Bluetooth connection open until the PC closes it, for up
to 10 seconds, so the last bytes are not lost.

The RFCOMM services are registered with `listenUsingRfcommWithServiceRecord`, so the phone has to
be paired with the PC in the operating system's Bluetooth settings and the radio link is encrypted
underneath TLS. Bluetooth allows one connection per service between two devices, which is why
transfers have their own service and run one at a time.

The phone ignores TCP and UDP peers whose address is not private IPv4 or link-local. It takes at
most eight connections that have not identified themselves yet, two per network address, and pipes
at most four Bluetooth connections per service. The phone recognizes its own loopback pipes by their originating ports.

### Away mode

With `link.away` on, the PC listens on TCP 47824 on all interfaces. The phone dials an advertised
endpoint, sends the preface and waits for acceptance. The phone then splices the socket to its local
TLS server on loopback. The PC starts TLS as the client with the existing pinned phone certificate.
The route preference is Wi-Fi, Bluetooth, then Away. While connected over Away, the PC keeps looking
for local routes and switches after a local `welcome`, but not while a transfer or stream is open over
an Away pipe; it switches once none is. Disconnect, forgetting the phone, turning Away off and a lost Away link still end them.
The phone tries the saved endpoints in their
advertised order. It retries when it has no session, subject to the disconnect rules below.

The phone sends precisely 93 bytes before TLS:

| Bytes | Field |
| :--- | :--- |
| 0–3 | ASCII `DUA1` |
| 4 | Kind, `0` for control or `1` for a pipe |
| 5–12 | Unix time in seconds, signed 64-bit big-endian |
| 13–28 | A random 16-byte nonce |
| 29–60 | For a pipe, the announced 32-byte id. For control, 32 random bytes that the PC ignores |
| 61–92 | HMAC-SHA256 of bytes 0–60 using key `K` |

`K` is SHA-256 of the raw 32-byte pairing token. The PC replies with the single byte
`0x01` before starting TLS and gives the TLS handshake 10 seconds in all. It closes silently on invalid
magic or kind, a preface incomplete after two seconds, timestamps more than 120 seconds off, a tag
that matches no paired phone, a nonce seen in the previous five minutes, or a pipe id it is not
waiting for. A preface that is authentic but outside the clock window leaves one log line a minute.
The PC reads exactly 93 bytes, asynchronously, before making these checks, and checks the tag off
its UI thread against the paired phone's key. It admits at most 64 unfinished prefaces at a time and
at most two per source address (an IPv6 source is one address per /64). A source that sent 20
connections in a minute that failed the preface is refused until the minute passes. Connections that
passed the preface are not counted, and a source that passed one in the last 10 minutes is not
refused for failures. The PC keeps at most 4096 sources in each table. A connection keeps its
unfinished-preface slot until the PC has decided on it. The PC records a nonce only for a preface
that it will act on (a control connection it expects now, or an unclaimed pipe it is waiting for), keeps
at most 4096 nonces for five minutes each, and refuses further prefaces while that table is full.
The PC sends the endpoints after every `welcome` and whenever the list changes:

```json
{"t":"awayEndpoints","endpoints":["203.0.113.7:47824","[2001:db8::10]:47824"]}
```

The order is the PC's custom address if set, the router's public external IPv4 address and mapped
port, then the PC's global non-temporary IPv6 addresses with port 47824. The PC uses Windows UPnP to
map external TCP 47824 or a free external port to TCP 47824 on the PC. It refreshes the mapping while
Away is on and records the mapping it made (external port, the PC address and the port it points at)
in `away-mapping.json` in Duet's data folder. When the PC's address changes, when Away is off, when
Duet exits, and at start-up, it removes every TCP mapping described "Duet" that points at one of the
PC's current addresses and the recorded mapping, so a crash or a new address cannot leave a forward
behind. The record is kept until the router has removed that mapping or no longer has it. The phone saves the list per paired
PC. Away off, or `Connect over` set to Wi-Fi or Bluetooth only, closes the listener and publishes an empty list. If the home address changes while the
phone is away, it learns the new address the next time it connects at home.

Pairing, discovery, Hands-free setup, USB and wireless scrcpy, and the phone update hand-off require
a local route. The PC's own update check remains available. Control messages, streams and transfers
use their usual authentication and protocol on Away. Video on Away is capped at 1280 pixels on the
longest side, 30 frames a second and an encoder target of 3 Mbit/s. Phone-to-PC audio keeps its normal format; PC-to-phone audio (`pcAudio`) uses AAC-LC at 96 kbit/s on Away instead of 128 kbit/s.

Both apps show "Connected · Away" with "Directly over the internet. May use mobile data." The switch
is "Away mode" with "Stay connected when the phone and PC are on different networks. Opens one port
on your router."

## Discovery

On Wi-Fi the PC sends `discover` to the broadcast address of every IPv4 interface that is up, every
3 seconds, from an ephemeral port. It does so while it has no session, while its pairing view is
open, and while its session runs over Away or over Bluetooth and it is allowed to move to Wi-Fi. It does not probe when it
is set to connect over Bluetooth only:

```json
{"t":"discover","v":1,"pcId":"7f3c…","pcName":"DESKTOP-AMR"}
```

The phone answers by unicast to the sender's address and port:

```json
{"t":"announce","v":1,"id":"b41e…","name":"Galaxy S24","model":"SM-S921B","manufacturer":"samsung","port":47821}
```

`id` is a random UUID created on first launch and kept for the life of the install. Two optional
flags appear only when true: `"disconnected": true` while the phone's user has disconnected, and
`"resume": true` from when the phone's user chose Connect until its next session starts or the user
disconnects again (see Disconnecting). The PC also connects straight to the last address it saw for
a paired phone, so a sleeping phone that misses a broadcast is still found. From `announce` and
`welcome` the PC keeps `name`, `model` and `manufacturer` without control characters and cut to 64
characters.

Over Bluetooth there is no broadcast. The PC opens a connection to the Duet service of a phone that
Windows has paired, sends the same `discover` line as its first line inside TLS, and the phone
answers with one `announce` line and closes. The phone answers a `discover` first line the same way
on a TCP connection. The PC does this every 10 seconds for the phones Windows has paired while its
pairing view is open, and for its paired phone while disconnected: every 15 seconds while the phone
answers, backing off to 2 minutes while it does not.

Announces are not authenticated, so the PC never acts on their flags alone (see Disconnecting).

## TLS

The phone's certificate is a self-signed EC P-256 certificate whose private key lives in
AndroidKeyStore under the alias `duet-tls`. TLS 1.2 or later. The PC does not check the
certificate chain; it compares the SHA-256 of the certificate's DER encoding (the fingerprint) with
the one pinned at pairing. While pairing there is nothing pinned yet, and the pairing code is what
proves both sides see the same certificate.

## Pairing

The PC opens a connection, picks 16 random bytes (`pcNonce`) and sends only their hash:

```json
{"t":"pair","v":1,"pcId":"7f3c…","pcName":"DESKTOP-AMR","commit":"<base64 of SHA-256(pcNonce)>"}
```

The phone answers with 16 random bytes of its own, and the PC then reveals its nonce:

```json
{"t":"pairNonce","nonce":"<base64 of 16 random bytes>"}
{"t":"pairReveal","nonce":"<base64 of pcNonce>"}
```

The phone checks that the revealed nonce hashes to the commit and otherwise answers `rejected` /
`malformed`; it skips any `ping` that arrives first, and closes the connection when the handshake,
the `pair` line and the reveal have not all arrived within 15 seconds. Both sides then compute the
pairing code: `SHA-256(certificate DER || pcNonce || phoneNonce)`, take the first four bytes as a
big-endian unsigned 32-bit integer, reduce it modulo 1 000 000 and print it as six digits with
leading zeros. Each side fixes its random bytes before it sees the other's, so nobody in the middle
can steer the two screens to the same code.

The PC shows the code; the phone shows the code with Pair and Decline. Until `paired`, the PC acts
on nothing but `pairNonce`, `paired` and `rejected`. It keeps pinging and waits up to 75 seconds;
the phone does not answer pings while it waits for its user. The phone waits at most 60 seconds,
then answers one of:

```json
{"t":"paired","token":"<base64 of 32 random bytes>"}
{"t":"rejected","reason":"declined"}
```

`reason` is `declined`, `timeout` (nobody answered), `busy` (another pairing request is on screen,
or one ended without being accepted in the last 10 seconds; the phone answers this to a valid
`pairReveal`, without showing anything) or `malformed` (which is also what an app from before this
exchange answers).

After `paired` the phone sends `welcome` and the session continues as if it had started with
`hello`. The PC stores the phone id, name, model, fingerprint, token, last address and port, and the
phone's Bluetooth address once it has connected that way. The phone stores the PC id, name and the
SHA-256 of the token.

## Session start

A paired PC opens every session with:

```json
{"t":"hello","v":1,"pcId":"7f3c…","pcName":"DESKTOP-AMR","token":"<base64>","app":"1.1.0","resume":false}
```

`resume` is true from when the PC's user chose Connect until the phone answers `welcome` or the
user disconnects again. The phone answers `rejected` (`reason`: `unknown-pc`, `bad-token`,
`disconnected` while disconnected and `resume` is false (on Away, unless the disconnect was
made on the PC and `resume` is true; see Disconnecting), or `malformed` for a first line of a known
type that is missing a field) and closes, or:

```json
{"t":"welcome","v":1,"id":"b41e…","name":"Galaxy S24","model":"SM-S921B","manufacturer":"samsung","android":"16","sdk":36,"app":"1.1.0"}
```

followed by `bluetooth`, `settings` (the settings the phone owns), `battery`, `ringState` and
`grants`, in that order, then `phoneInfo` and, when the phone wants agent updates, `beaconWatch`.
The PC answers `welcome` with `awayEndpoints`, `screenState`, `audioState`, `pcScreenState`, `pcAudioState`, `pcRingState`, `pcInfo`, `pcStatus`, `beacon` (when
there is something to say) and `settings` (the settings the PC owns). The phone holds one session at
a time. On a move to a preferred route, the PC opens the new session first and closes the previous
one when the phone answers `welcome`.

## Heartbeat

The PC sends `{"t":"ping"}` every 5 seconds and the phone answers `{"t":"pong"}`. The PC closes the
session after 15 seconds without receiving anything (30 seconds over Bluetooth), and the phone
after 15 seconds. On the Away route the PC pings every 45 seconds and both sides close after 105
seconds without receiving anything.

## Phone to PC

| Message | Meaning |
| :--- | :--- |
| `{"t":"battery","level":82,"charging":true}` | Sent at session start and whenever the level or charging state changes |
| `{"t":"bluetooth","state":"ready"}` | Whether the PC can reach the phone over Bluetooth. `state`: `ready` (both services are listening), `off` (Bluetooth is off), `denied` (Duet does not hold Nearby devices) or `unsupported`. Sent at session start and on every change |
| `{"t":"grants","projectMedia":false,"overlay":true,"secureSettings":false,"accessibility":false,"legacyWireless":false}` | The one-time grants and the control service (see One-time grants). Sent at session start, in answer to `checkGrants`, and whenever a value changes |
| `{"t":"notification","key":"0\|com.whatsapp\|…","package":"com.whatsapp","app":"WhatsApp","title":"Sam","text":"On my way","time":1795000000000}` | A new or updated notification, when mirroring is on. Ongoing notifications, group summaries, notifications with no title and no text, and Duet's own are not sent |
| `{"t":"notificationRemoved","key":"…"}` | The notification was dismissed on the phone |
| `{"t":"clipboard","text":"…","manual":true,"private":true}` | Put this text on the PC clipboard (see Clipboard). `manual` is present on a send the person asked for. `private` is present when the source marked the clip private. Either side refuses to send text whose line would reach 1 MiB |
| `{"t":"phoneInfo",…}` | Facts about the phone for the PC's Phone page (see Device information). Sent at session start and every 60 seconds |
| `{"t":"ringPc"}` / `{"t":"stopRingPc"}` | Ring the PC, or stop it (see Find my device) |
| `{"t":"lockPc"}` | Lock the PC (Windows' Lock, like Windows+L) |
| `{"t":"pcMediaKey","key":"playPause"}` | Press a media or volume key on the PC (see PC media remote and Open on PC) |
| `{"t":"openUrl","request":4,"url":"https://example.com/page"}` | Open a link on the PC (see PC media remote and Open on PC) |
| `beaconWatch`, `beaconDecide`, `beaconPrompt`, `beaconAck`, `beaconDetail` | The Beacon extension (see Beacon extension) |
| `{"t":"audioRequest","on":true}` | The person asked on the phone (the app, a quick-settings tile, an app shortcut, or Stop in the Duet notification) to start (`true`) or stop (`false`) playing the phone's audio on the PC. With `false` the phone also ends its audio stream itself |
| `{"t":"screenRequest","on":true}` | The same for showing the phone's screen on the PC |
| `{"t":"pcScreenRequest","request":7,"on":true,"monitor":"\\\\.\\DISPLAY1","maxSize":1920,"maxFps":60}` | Ask to view and control the PC's screen (see PC screen stream). `request` is a positive number the phone chooses and increases for each request; the PC ignores an `on` request that is not newer than the last one it saw on this session. `monitor` is an `id` from `pcScreenState`. `monitors`, optional, lists one to eight ids to show together in one picture, with `monitor` as its first entry; a PC that does not report `multi` ignores it and shows `monitor`, and an id that is not attached ends the request with `monitor-lost`. `maxSize` (2 to 8192, the longest side) and `maxFps` (1 to 120) are the phone's decoder limits. One request is pending or active per session |
| `{"t":"pcScreenRequest","request":7,"on":false}` | Cancel or stop the request with that number. A different number is ignored |
| `{"t":"pcAudioRequest","request":3,"on":true}` | Ask to play the PC's sound during a running PC screen session (see PC audio stream). `request` is a positive number that increases for each request on this session; one request is pending or active per session |
| `{"t":"pcAudioRequest","request":3,"on":false}` | Cancel or stop the PC audio request with that number, leaving the PC screen stream running. A different number is ignored |
| `{"t":"fileOffer","id":"c2…","name":"IMG_2041.jpg","size":2481152,"mime":"image/jpeg"}` | The user shared a file to the PC; the PC fetches it |
| `{"t":"ringState","ringing":false}` | Whether the phone is ringing. Sent at session start and whenever ringing starts or stops, including when the user stopped it on the phone or it ran out after 60 seconds |
| `{"t":"disconnect"}` | The phone's user disconnected; the phone closes the session (see Disconnecting) |
| `{"t":"adb","tlsPort":37411}` | Only for the wireless debugging migration: the answer to `enableWirelessDebugging` (see Wireless debugging migration) |
| `{"t":"wirelessDebuggingState","id":"4f1c9a0b7d2e","on":true,"port":37123}` | Answer to a `wirelessDebugging` request that turns it on (see Wireless scrcpy). `id` echoes the request's `id`; the PC ignores an answer with any other `id`. With `on: false`, `error` (optional) is `needs-extras`, `needs-wifi`, `network-not-allowed` or `unavailable` |

## PC to phone

| Message | Meaning |
| :--- | :--- |
| `{"t":"audioState","state":"on","via":"wifi"}` | Phone audio playing on the PC. `state`: `idle`, `connecting` or `on`. `via`, only with `on`: `wifi` (an audio stream), `bluetooth` or `scrcpy`. `error`, only with `idle` after a failure: `bluetooth-unavailable`, `needs-wifi`, `needs-extras`, `network-not-allowed`, `not-authorised`, `busy`, `declined`, `timeout` or `unavailable`. Sent after `welcome` and on every change. Drives the phone's audio button, tile and notification |
| `{"t":"screenState","state":"on","via":"scrcpy"}` | The same for the screen. `via`, only with `on`: `duet` or `scrcpy`. `error`, only with `idle` and only after a failure: `needs-wifi`, `needs-extras`, `network-not-allowed`, `not-authorised`, `busy`, `declined`, `timeout` or `unavailable` |
| `{"t":"pcScreenState","enabled":true,"state":"idle","multi":true,"monitors":[{"id":"\\\\.\\DISPLAY1","name":"Display 1","width":2560,"height":1440,"primary":true,"x":0,"y":0}]}` | The PC's screen sharing (see PC screen stream). `enabled` is the PC-only switch "Allow this phone to view and control this PC", off by default and tied to the current pairing. `state`: `idle`, `connecting` or `on`. `monitors` is left out while `enabled` is false; `x` and `y` are each monitor's top-left corner on the Windows desktop, in pixels. `multi` is `true`, and otherwise left out, when the PC can show several monitors in one picture (Duet 2.11.0 and later). `request` is present for a current request or its terminal result, and `error`, only with `idle` and `request`, names why it ended: `disabled`, `needs-stream-route`, `no-session`, `declined`, `timeout`, `locked`, `secure-desktop`, `monitor-lost`, `connection-lost`, `stopped-on-pc` or `unavailable`. `elevated` is `true`, and otherwise left out, when the PC can also show its lock screen and administrator prompts (see Lock screen and administrator prompts): the phone then offers Ctrl+Alt+Del. Sent after `welcome` and on every change. A phone shows the feature only after one arrives on the current session |
| `{"t":"pcAudioState","enabled":true,"state":"idle"}` | The PC's sound sharing inside PC screen (see PC audio stream). `enabled` mirrors the PC-only PC screen switch. `state`: `idle`, `connecting` or `on`. `request` is present for a current request or its terminal result, and `error`, only with `idle` and `request`, names why it ended: `disabled`, `needs-stream-route`, `no-session`, `busy`, `declined`, `timeout`, `locked`, `secure-desktop`, `monitor-lost`, `capture-lost`, `connection-lost`, `stopped-on-pc` or `unavailable`. Sent after `welcome` and on every change |
| `{"t":"checkGrants"}` | Check the grants again now; the phone answers with `grants` |
| `{"t":"ring"}` / `{"t":"stopRing"}` | Ring the phone at alarm volume until stopped on either side |
| `{"t":"clipboard","text":"…","manual":true,"private":true}` | Put this text on the phone clipboard (see Clipboard) |
| `{"t":"pcInfo",…}` | Facts about the PC for the phone's PC page (see Device information). Sent after `welcome` and every minute |
| `{"t":"pcStatus",…}` | Live status for the phone's Home and PC page (see Device information) |
| `{"t":"pcRingState","ringing":true}` | Whether the PC is ringing. Sent after `welcome` and whenever it starts or stops |
| `{"t":"openUrlResult","request":4,"ok":true}` | The answer to `openUrl` (see PC media remote and Open on PC) |
| `beacon`, `beaconResult` | The Beacon extension (see Beacon extension) |
| `{"t":"unpair"}` | Forget this PC; the phone closes the session |
| `{"t":"unpaired"}` | Phone to PC: the phone's user forgot this PC. Sent on the authenticated session just before the phone drops its trust and closes. The PC handles it like `rejected` / `unknown-pc`: it forgets the phone, stops every retry, and offers to pair again |
| `{"t":"disconnect"}` | The PC's user disconnected; the phone closes the session (see Disconnecting) |
| `{"t":"enableWirelessDebugging"}` / `{"t":"disableWirelessDebugging"}` | Only for the wireless debugging migration (see Wireless debugging migration) |
| `{"t":"wirelessDebugging","on":true,"id":"4f1c9a0b7d2e"}` | Ask the phone to turn wireless debugging on for wireless scrcpy, or off and restore Developer options and adb settings (see Wireless scrcpy). `id` is a new random string for every request; an off message repeats the `id` of the request it ends and gets no answer |

Both directions also carry `settings` and `setSetting` (see Shared settings) and `features` (see
Only selected features).

## Shared settings

Each shared setting has one owner, the device that stores and applies it. Either side can change
it unless the setting is marked phone-only:

```json
{"t":"settings","values":{"clipboard.mode":"both","screen.fps":"auto"}}
{"t":"setSetting","id":"clipboard.mode","value":"off"}
```

`settings` carries the values its sender owns. The phone sends it at session start and on every
change; the PC sends it after `welcome` and on every change. `setSetting` asks the owner to change
one value. The owner checks it, applies it and answers with `settings`; a PC that refuses a value
sends its `settings` again. Unknown ids, values of the wrong type and values outside the list are
ignored.

| Id | Owner | Values | Default |
| :--- | :--- | :--- | :--- |
| `audio.over` | PC | `"auto"`, `"wifi"`, `"bluetooth"`, `"scrcpy"` | `"auto"` |
| `audio.playbackVolume` | PC | Integer from `0` (muted) to `100` (full volume) | `100` |
| `audio.silencePhone` | phone | `true`, `false` | `true` |
| `camera.enabled` | PC | `true`, `false` | `true` |
| `camera.facing` | PC | `"back"`, `"front"` | `"back"` |
| `camera.orientation` | PC | `"auto"`, `"landscape"`, `"portrait"` | `"auto"` |
| `camera.quality` | PC | `"saver"`, `"balanced"`, `"high"` | `"balanced"` |
| `camera.fps` | PC | `30`, `60` | `30` |
| `screen.method` | PC | `"duet"`, `"scrcpy"` | `"duet"` |
| `screen.fps` | PC | `"auto"`, `30`, `60`, `90`, `120` | `"auto"` |
| `screen.quality` | PC | `"saver"`, `"balanced"`, `"high"` | `"balanced"` |
| `screen.size` | PC | `1280`, `1920`, `2560`, `"native"` | `1920` |
| `pcScreen.fps` | PC | `"auto"`, `30`, `60`, `90`, `120` | `30` |
| `pcScreen.quality` | PC | `"saver"`, `"balanced"`, `"high"` | `"saver"` |
| `pcScreen.size` | PC | `1280`, `1920`, `2560`, `"native"` | `1920` |
| `clipboard.mode` | PC | `"off"`, `"pcToPhone"`, `"phoneToPc"`, `"both"` | `"both"` |
| `clipboard.sync` | PC | `true` when `clipboard.mode` is not `"off"`; setting `true` or `false` sets `"both"` or `"off"` | `true` |
| `notifications.mirror` | PC | `true`, `false` | `true` |
| `link.stopOnLock` | PC | `true`, `false` | `true` |
| `link.away` | PC; the phone may only turn it off | `true`, `false` | `false` |
| `link.awayAddress` | PC, never from the phone | Custom host name or IP address with optional port (defaults to 47824), or an empty string | `""` |
| `phone.bankingSafe` | phone only | `true`, `false` | `true` |
| `notification.quickAction` | phone | `"audio"`, `"screen"`, `"clipboard"`, `"ring"`, `"none"` | `"audio"` |

`phone.bankingSafe` is announced in the phone's `settings` and is read-only on the PC. The phone
ignores PC `setSetting` requests for this id.

The phone remembers `link.away` per paired PC and can change it from the phone, including while
disconnected. Because it opens a port on the internet, only the PC's own user can turn Away on: the PC ignores a `setSetting` for `link.away` with `true`
and one for `link.awayAddress` from the phone, and answers the first with its current `settings`. The custom
address is edited on the PC and included in the advertised endpoints.

`notification.quickAction` is the button on the phone's own ongoing notification ("Notification
button" in its Settings): Play phone audio, Show phone screen, Send clipboard or Ring PC. It is hidden while the
thing it starts is already running, because that item's Stop button is shown instead.

`notifications.mirror` decides whether the phone sends notifications at all. A phone upgraded from
a version that kept this switch on the phone, set to off, asks the PC once to turn it off.

## Only selected features

Either device can keep only some features and switch every other one off:

```json
{"t":"features","only":true,"selected":["audio","messages"],"changed":1764770000000}
```

`only` is the switch "Only selected features", `selected` the ids of the features kept while it is
on, and `changed` the Unix time in milliseconds of the last edit. Each device stores its copy and
sends it after every `welcome` and on every local edit. A receiver adopts and saves a message only
when its `changed` is greater than its own, and otherwise ignores it; there is no answer. A local
edit is stamped with the current time, or one more than the stored `changed` if that is later, so
it replaces the value both devices hold. Ids a device does not know are kept and ignored. Turning
the switch on with no known id selected selects every feature.

| Id | Feature |
| :--- | :--- |
| `screen` | Phone screen, with scrcpy over Wi-Fi and USB |
| `pcScreen` | PC screen and PC sound |
| `audio` | Phone audio |
| `media` | Phone media |
| `camera` | Camera |
| `messages` | Messages |
| `calls` | Calls |
| `notifications` | Notifications |
| `photos` | Photos |
| `files` | Files and phone storage |
| `clipboard` | Clipboard |
| `ring` | Find my device: Ring phone, Ring PC and Lock PC |
| `dnd` | Status and Do Not Disturb |
| `pcRemote` | PC media and Open on PC |
| `agents` | The Beacon extension |

A feature that is off ignores its session messages, answers its connections and streams with
`rejected` / `unavailable`, sends nothing and stops what it was doing. Pairing, settings, device
information, the one-time grants and app updates are always on. A device older than 2.11.0 ignores
`features` and keeps every feature; what it asks of a feature that is off is ignored or refused.

## Device information

The phone sends `phoneInfo` at session start and every 60 seconds. The PC sends `pcInfo` after
`welcome` and every minute. It sends `pcStatus` after `welcome` and whenever the PC locks or
unlocks, and otherwise on a meaningful change, at most once every 10 seconds while connected.

```json
{"t":"phoneInfo","android":"16","securityPatch":"2026-11-01","model":"samsung SM-S921B","battery":{"level":81,"charging":true,"temperature":31.5,"health":"good"},"storage":{"free":64000000000,"total":256000000000},"memory":{"free":3000000000,"total":8000000000},"display":{"width":1080,"height":2340,"refresh":120},"network":{"type":"wifi","address":"192.168.1.20","linkMbps":866},"uptimeSeconds":93600,"app":"1.3.0"}
{"t":"pcInfo","name":"DESKTOP-AMR","windows":"Windows 11 25H2 (build 26200)","battery":{"level":64,"charging":false},"uptimeSeconds":5400,"app":"1.3.0"}
{"t":"pcStatus","locked":false,"idleSeconds":42,"cpu":17,"memoryUsed":9123456789,"memoryTotal":34359738368,"diskFree":120034123776,"diskTotal":511101108224,"battery":{"level":80,"charging":true},"network":"ethernet"}
```

In `phoneInfo`, `model` is the manufacturer and model; `battery` may be missing; `health` is
`good`, `overheat`, `cold`, `dead`, `over-voltage` or `unknown`; storage and memory are in bytes;
`refresh` is the display's highest refresh rate; `network.type` is `wifi`, `ethernet`, `cellular`,
`other` or `none`, and `address` and `linkMbps` may be `null`. In `pcInfo`, `battery` appears only
on a PC with a battery. The phone keeps at most 120 characters of each value and drops control
characters.

In `pcStatus`, `locked` is the desktop session lock state, `idleSeconds` is time since the
last desktop input, and `cpu` is whole-system utilization in percent. Memory values describe
physical RAM in bytes. Disk values describe the Windows system drive in bytes. `battery` is omitted
on PCs without a battery reading, and `network` is `ethernet`, `wifi` or `none`.

## Find my device

`ring` and `stopRing` ring the phone at alarm volume; the phone reports `ringState`. In the other
direction, `ringPc` makes the PC play a looping alarm sound and show a small window with Stop, for
at most 60 seconds; `stopRingPc` stops it. The PC reports `pcRingState` whenever it starts or
stops. `lockPc` locks the PC.

## Clipboard

`clipboard.mode` says which directions sync by themselves. Duet for Windows 1.5 and later reads
an older `ClipboardSync` setting as `both` (on) or `off`. It also publishes `clipboard.sync` and accepts
it in `setSetting`; both are kept for phones on Duet 1.4.2 and older.

- PC to phone, in `pcToPhone` and `both`: the PC watches its clipboard and sends new text or
  pictures without a notification. It skips clips it has just received or sent and sends only
  messages that fit within the line limit.
- Phone to PC, in `phoneToPc` and `both`: when `phone.bankingSafe` is false, the phone sends its
  clipboard automatically when Duet comes to the front or the control service notices a copy.
  When `phone.bankingSafe` is true, only manual sends are allowed from the phone. Automatic routes
  skip clips the phone has just received or sent.

A send the person asked for carries `"manual": true`: Send clipboard now on either side, the
phone's notification action, share sheet and shortcut, `copy` or `cut` from the mirror window, and
the PC's clip before `paste`. Each side puts a manual clip on its clipboard in every mode, and an
automatic one only when the mode includes that direction. The PC shows a notification for a manual
clip from the phone when the mode does not include phone to PC.

Both `clipboard` and `clipboardImage` carry `"private": true` when the source marks a clip private.
Omitting the field means false. Android reads and writes the clip description's
`android.content.extra.IS_SENSITIVE` flag. Windows treats the exclusion format or either history
or cloud permission with DWORD zero as private. On receipt, Windows writes
`ExcludeClipboardContentFromMonitorProcessing`, `CanIncludeInClipboardHistory` (DWORD zero)
and `CanUploadToCloudClipboard` (DWORD zero). Duet omits private content from its feedback
and logs. Duet 2.5 receivers ignore the new field.

## Disconnecting

Either side's user can disconnect. Both sides then keep a persisted disconnected flag: the PC stops
reconnecting, the phone answers `hello` and the first line of a stream with `rejected` /
`disconnected`, and any stream stops.

- The side that disconnects sets its flag, sends `{"t":"disconnect"}` if a session is open, and
  closes it. The other side sets its flag when it receives that message.
- When the phone's user disconnects with no session open, its `announce` carries
  `"disconnected": true`. The PC learns it from the `rejected` / `disconnected` answer to its next
  `hello`, not from the flag.
- On Away the phone stops dialling when its user disconnected. When the PC disconnected, the phone
  keeps dialling, and the PC refuses until its user connects again. When the phone reconnects after
  its user disconnected, the PC accepts the new connection. After a restart the PC loses the
  origin of a saved disconnect and says "Connect on both devices while away."
- On Away the phone accepts a `hello` while disconnected only when the disconnect was made on the
  PC and the `hello` carries `"resume": true`. An accepted `hello` with `"resume": true`, on any
  route, clears the phone's flag.

- PC Connect clears the PC's flag. Every `hello` then carries `"resume": true`, which clears the
  phone's flag, until the phone answers `welcome` or the PC's user disconnects again.
- Phone Connect clears the phone's flag; its `announce` carries `"resume": true` until its next
  session starts or its user disconnects again. A PC that sees it sends `hello` with
  `"resume": false` and clears its own flag when the phone answers `welcome`. A forged `resume`
  therefore changes nothing: the real phone, still disconnected, answers `rejected`.

## File transfers

A transfer is its own TLS connection. It uses the session port on Wi-Fi, the Duet transfer service
over Bluetooth or an Away pipe. The first line authenticates and says what follows:

```json
{"t":"fileGet","pcId":"7f3c…","token":"<base64>","id":"c2…"}
```

The phone writes exactly `size` raw bytes of the offered file and closes. When it cannot serve the
file (a wrong token, an offer it no longer holds, a file it can no longer open) it closes without
writing anything, and a file that fails part-way ends short of `size`.

```json
{"t":"filePut","pcId":"7f3c…","token":"<base64>","name":"report.pdf","size":120394,"mime":"application/pdf"}
```

The PC writes exactly `size` raw bytes; the phone saves them to `Downloads/Duet` and answers
`{"t":"fileSaved","name":"report.pdf"}` (the name it was saved under) or
`{"t":"rejected","reason":"…"}`. The answer always comes after the phone has read the bytes:
`storage-permission` (Android 9 and older without the Storage permission) or `save-failed`. A wrong
token closes the connection without an answer.

Both sides give up on a transfer after 30 seconds without progress.

## App updates

Duet for Windows downloads each release from GitHub, checks every file against the SHA-256 in the
asset's `digest`, and offers the phone app to the phone when it holds a verified APK newer than the
`app` in `welcome`. The hand-off runs on a local route. Development builds (`0.0.0`) are never offered an update.
The automatic check downloads in the background. A check the person asks for on About that finds
a newer Duet for the PC stops at "Duet X.Y.Z is available" with the release notes and downloads
nothing until they choose "Download and install", which shows progress, can be cancelled and
starts the install once the files are verified; the phone is not offered that update before then.
When only the phone needs the update, the APK is still downloaded straight away. A background
check (the timer, or a phone that is behind connecting or asking) downloads as before, even while
About shows the found update. None of this changes the messages below.

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| PC to phone | `{"t":"appUpdate","version":"1.3.2","size":1589395,"sha256":"<hex>","notes":"…"}` | A verified update is ready. Sent after `welcome` and when it changes; `notes` is plain text, at most 8 KiB |
| phone to PC | `{"t":"appUpdateFetch","version":"1.3.2"}` | Send it. The PC ignores a fetch for any version other than the one it offered |

On a fetch the PC opens a transfer, like `fileGet`, with the first line
`{"t":"appUpdateGet","pcId":"7f3c…","token":"<base64>","version":"1.3.2"}`, writes exactly `size`
bytes of the APK and closes. The phone writes nothing back, and checks the size and SHA-256 before
installing.

## Streams

A stream is its own TLS connection for live media. The phone-to-PC kinds are `camera`, `screen`
and `audio`. The phone runs at most one of each at a time. Two PC-to-phone kinds, `pcScreen` and
`pcAudio`, carry the PC's video and sound to the phone (see PC screen stream and PC audio stream). On Wi-Fi the PC opens streams at the session
address and port. On Away it requests a pipe. Bluetooth has no TLS media streams. Both sides set
TCP no-delay and neither sends `ping` on the stream.

### Away pipes

For each stream or transfer, the PC creates a fresh 32-byte random id and sends it as 64 lowercase
hexadecimal characters on the Away control session:

```json
{"t":"awayPipe","id":"<64 hex>","for":"pcScreen"}
{"t":"awayPipeRefused","id":"<64 hex>","reason":"unavailable"}
```

`for` is the type of the normal first line, such as `screen`, `pcScreen`, `pcAudio`, `filePut` or `mediaGet`.
The PC waits up to 30 seconds for a preface of kind 1 with that id. The phone tries the endpoints
in order. It accepts requests from a live authenticated Away control session for that PC and checks
the first line on the pipe against the announced type and the ordinary Wi-Fi rules. An unsupported,
unavailable or unapproved request gets `awayPipeRefused` on the control session with its id and
reason. `pcScreen` and `pcAudio` pipes still require an approved request that has not joined its stream. The PC
stops waiting when the request is refused, the session closes, or the route moves. Pipe ids are
single use.

The first line authenticates like a file transfer, and its type names the kind of stream:

```json
{"t":"camera","pcId":"7f3c…","token":"<base64>","facing":"back","width":1280,"height":720,"fps":30,"bitrate":4000000}
```

As on every connection, the phone closes it when the TLS handshake and this line have not both
arrived within 15 seconds. A wrong `pcId` or token closes the connection without an answer. A first
line of a known kind that is missing a field, or has a field of the wrong type or a value out of
range, gets `rejected` / `malformed`; the phone checks the fields before the token. The phone
accepts a stream only while it has a session with the same PC; otherwise it answers `rejected` /
`no-session`. Ranges are checked when a line is decoded:

| Value | Range |
| :--- | :--- |
| `fps` (camera, screen) | 1 to 120 |
| `bitrate` (first line or `bitrate` line) | 100,000 to 50,000,000 |
| `maxSize` (screen) | 144 to 8192 |
| `width`, `height` (camera) | 16 to 8192 |

The phone then writes JSON lines: any number of

```json
{"t":"streamPending","reason":"tap"}
```

while it waits for the person holding the phone (the same reason can come more than once):

| Pending reason | Kinds | The phone is waiting for |
| :--- | :--- | :--- |
| `permission` | all | The person's agreement on Duet's one-time "Before you share" page (all kinds, until agreed once), or the camera or record-audio permission (`camera`, `audio`) |
| `tap` | all | A tap on its notification |
| `consent` | `screen`, `audio` | An answer in Android's screen-sharing dialog |

Then it writes exactly one of `{"t":"streamReady",…}`, whose other fields belong to the kind, or
`{"t":"rejected","reason":"…"}` followed by close:

| Reason | Meaning |
| :--- | :--- |
| `needs-wifi` | The connection came through one of the phone's Bluetooth pipes (a stream of the legacy kinds) |
| `needs-stream-route` | The same for a `pcScreen` or `pcAudio` stream: the connection's route cannot carry streams, an Away pipe is old or unmatched, or a local stream arrives while the control session is on Away |
| `disconnected` | The phone's user has disconnected (see Disconnecting) |
| `no-session` | The phone has no session with this PC right now |
| `busy` | The phone already runs a stream of this kind, for this PC or another |
| `timeout` | Nobody acted on the phone within 60 seconds |
| `unavailable` | The phone cannot produce the stream that was asked for (see each kind) |
| `declined` | The person refused Android's screen-sharing dialog, or the stream was stopped on the phone before it was ready (see Ending a stream) |
| `malformed` | The first line is missing a field or has one of the wrong type or value |

For the three phone-to-PC streams, `streamReady` is the last line the phone writes. Every byte after its `\n` belongs to a packet, so
a reader must not take bytes past that newline into its line buffer. Each packet is:

| Field | Bytes | Contents |
| :--- | :--- | :--- |
| `flags` | 1 | Bit 0: codec configuration. Bit 1: key frame. Bit 2: end of stream. Bit 4: screen keepalive, when requested by the PC |
| `pts` | 8 | Signed, big-endian: presentation time in microseconds |
| `length` | 4 | Unsigned, big-endian: the length of the payload in bytes |
| payload | `length` | The data |

The PC treats a `length` above 4 MiB (4 194 304 bytes) as a protocol error and closes the
connection.

The phone ends a stream that is ready with an end packet: `flags` 4, `pts` 0 and the reason in
UTF-8 as the payload. It closes the connection right after. The reason is `stopped-on-phone` (see
Ending a stream), `camera-lost` (see Camera stream), `capture-lost` (see Sharing the screen and
audio) or `silent` (see Audio stream). A connection that closes after `streamReady` without an end packet was lost.

For those streams, PC to phone, the connection carries JSON lines for its whole life, before and after `streamReady`.
The phone ignores unknown types, lines it cannot read and lines with a value out of range (a
`bitrate` line outside the range above changes nothing), and an audio stream ignores every line.

| Message | Meaning |
| :--- | :--- |
| `{"t":"keyframe"}` | Camera and screen: make a key frame as soon as possible |
| `{"t":"bitrate","value":2000000}` | Camera and screen: change the encoder's bitrate, in bits per second. Duet for Windows does not send it |
| `{"t":"facing","value":"front"}` | Camera: switch cameras (see Camera stream) |
| `{"t":"orientation","value":"landscape"}` | Camera: change the orientation (see Camera stream) |
| `pointer`, `scroll`, `key`, `text` | Screen: control (see Screen stream) |

Before the first stream of any kind, the phone asks its person once to agree to sharing on a
"Before you share" page and sends `streamPending` `permission` while it waits. This counts towards
the same 60 seconds as the rest of start-up, and the agreement is remembered.

The PC gives up when connecting or a step of the TLS handshake takes more than 4 seconds, when no
line arrives for 75 seconds before `streamReady`, and when nothing arrives for 15 seconds after it.
The phone has no read timeout on a stream once it has accepted the first line; how long it waits
for the person depends on the kind.

### Ending a stream

Either side stops a stream by closing the connection; the PC sends nothing first. The phone ends a
stream itself, with an end packet `stopped-on-phone` once it is ready or `rejected` / `declined`
before:

- when the person stops it on the phone, in the app or with Stop in the Duet notification (for
  audio and the screen the phone also sends `audioRequest` or `screenRequest` with `false`);
- when the session with the PC that opened it ends, unless a newer session replaced it, and at once
  when that PC sends `unpair` or `disconnect` or the phone's user forgets that PC;
- when the phone's user disconnects, for every stream;
- when Duet's service on the phone stops, for every stream. The phone then waits at most 300 ms for
  the end packets before it closes every connection.

Duet for Windows closes its streams when its session ends and when its user forgets the phone. It
closes a screen or audio stream when its user stops it, when the phone sends `screenRequest` or
`audioRequest` with `false`, when its user disconnects or pairs another phone, when the PC locks or
sleeps (if Stop streaming when this PC locks or sleeps is on), and the screen stream when its user
closes the mirror window. It does not try a screen or audio stream again by itself.

### What Duet for Windows reports

The PC reads a pending reason it does not know as `other`, a rejection reason it does not know (such
as `no-session`) as `unavailable`, and an end reason it does not know as `stopped-on-phone`.

When a screen or audio stream ends, the PC sends `screenState` or `audioState` `idle`. It adds
`error` with the reason when the reason is `needs-wifi`, `declined`, `timeout` or `unavailable`, and
`unavailable` for `busy`. Every other end (`stopped-on-phone`, `capture-lost`, a refused or lost
connection, a protocol error) gives `idle` with no `error`. When the PC cannot open its mirror
window or its audio player after `streamReady`, or cannot hand it a packet, it closes the stream and
reports `unavailable`. On a Bluetooth session it does not open a screen stream and reports
`needs-wifi` at once.

## Camera stream

The first line asks for a camera:

| Field | Meaning |
| :--- | :--- |
| `facing` | `back` or `front`: the camera to start with |
| `width`, `height` | The picture size in pixels. The phone encodes exactly this size |
| `fps` | The frame rate wanted |
| `bitrate` | The encoder's bitrate in bits per second |
| `orientation` | Optional, `auto` when left out: `auto`, `landscape` or `portrait` |

Duet for Windows asks for the size and frame rate an app on the PC opened its camera with
(1280x720 or 1920x1080, at 30 or 60 fps), capped by `camera.fps` and by the rates the phone last
listed. The bitrate is 4 000 000 bits per second for 1280x720 or 8 000 000 for 1920x1080, times 0.5,
1 or 2 for `camera.quality` `saver`, `balanced` or `high`. When `streamReady` shows that a different
rate fits, it opens the stream again at that rate.

Only one camera stream runs at a time; a second one gets `busy`. To start, the phone goes through
these steps in order, and again each time it is woken:

1. Without the camera permission it sends `streamPending` `permission` and shows a notification
   that opens Duet, which asks for the permission. It tries again whenever Duet's screen comes to
   the front.
2. With the permission, on Android 11 and later, it asks Android to let its service use the camera,
   which Android allows only when Duet may use the camera at that moment, for example while Duet is
   on screen. On Android 8 to 10 it skips this question. When allowed, the camera opens with no
   `streamPending`.
3. If Android refuses and Duet may display over other apps (`SYSTEM_ALERT_WINDOW`, from the
   one-time grants or from Android settings), the phone starts an invisible activity of its own,
   once per request, and tries again when it opens or after 5 seconds.
4. Otherwise it sends `streamPending` `tap` and shows a notification, "Your PC wants to use the
   camera". Tapping it opens the same invisible activity, and the phone tries again. Opening Duet's
   screen does the same.

Start-up has 60 seconds in all; then the phone answers `rejected` / `timeout`. It answers
`rejected` / `unavailable` when it has no back or front camera, when the camera fails to open, and
when its encoder cannot produce `width` x `height`. Otherwise it answers:

```json
{"t":"streamReady","codec":"h264","width":1280,"height":720,"fps":30,"facing":"back","facings":["back","front"],"rates":[30,60]}
```

| Field | Meaning |
| :--- | :--- |
| `codec` | Always `h264` |
| `width`, `height` | Always the size that was asked for |
| `fps` | The frame rate the encoder is set to: the top of the camera's frame-rate range closest to the request |
| `facing` | The camera in use: the one asked for, or the phone's other camera when it has none facing that way |
| `facings` | The cameras the phone has, `back`, `front` or both |
| `rates` | Which of 30 and 60 fps the camera in use can deliver at this size |

The packets are H.264 with start codes (Annex B), as Android's encoder writes them. The first packet
is the codec configuration (SPS and PPS) with bit 0 set; key frames have bit 1 set. The phone makes
a key frame at the start and on `keyframe`, and no others. It asks the encoder for constant bitrate
and for its low-latency mode where the encoder supports them (low latency from Android 11), and for
no B-frames from Android 10. `pts` comes from the camera's timestamps, so it does not start at 0;
only the differences between packets mean anything.

Every frame is exactly `width` x `height`. With `auto` the phone turns the camera's image upright
for the way the phone is held, in steps of 90 degrees, scales it to fit and centres it on black, so
a phone held upright gives a portrait picture with black bars at the sides. `landscape` always
draws it as if the phone were held sideways, filling the frame, and `portrait` as if it were held
upright. `{"t":"orientation","value":…}` changes this during the stream. The front camera's image is
mirrored. The phone captures at the size the camera offers that is closest to the requested aspect
ratio and area. The exact size matters: Duet for Windows' camera shows only frames of the size the
app opened it with.

`{"t":"facing","value":"front"}` switches cameras. The phone ignores it when that camera is already
in use or the phone has none facing that way. Otherwise it closes the current camera, opens the
other, sends the stream's codec configuration again as a packet with bit 0 set and `pts` 0, asks
the encoder for a key frame, and carries on at the same size on the same connection. No second
`streamReady` follows. Duet for Windows takes that codec configuration packet as the confirmation of
the switch.

The phone ends a camera stream with `camera-lost` when the camera disconnects or reports an error
after it opened, when the encoder reports an error, when the capture session cannot be set up, when
the encoder produces nothing for 5 seconds, and when a switch cannot open the other camera.

Duet for Windows sends `keyframe` when its camera's decoder waits for a key frame, at most once a
second, `facing` when `camera.facing` changes, only if `facings` lists it, and `orientation` when
`camera.orientation` changes. It closes the stream about 5 seconds after the last app on the PC
closed the camera, when an app opens the camera at another size or rate (it then opens a stream to
match), when `camera.quality` or `camera.fps` changes (it then opens a new one), and when its user
turns the camera off. When a stream ends for another reason while its session still runs over
Wi-Fi and an app still has the camera open, it opens a new one 2 seconds later, doubling the wait
each time up to 30 seconds. After `declined` it does not try again until an app opens the camera again.

## Sharing the screen and audio

Screen and audio streams both need Android's screen capture (a media projection), and Android
allows one at a time. The phone therefore holds one projection for both: the first stream obtains
it, a stream of the other kind that starts meanwhile uses it without asking again, and the phone
stops it when the last stream using it ends. While it holds one, Duet's service runs with the
media projection foreground-service type. From Android 14 the phone asks Android for the whole
default display only.

To obtain the projection:

1. If Duet may start an activity at that moment, because it may display over other apps
   (`SYSTEM_ALERT_WINDOW`) or its own screen is in the foreground, the phone opens its capture
   activity straight away, with no notification and no `tap` line.
2. Otherwise it sends `streamPending` `tap` and shows a notification, "Your PC wants to show your
   screen" or "Your PC wants to play your audio". Tapping it opens the capture activity.

The capture activity asks Android for screen capture. Unless the phone holds the `PROJECT_MEDIA`
grant (see One-time grants), it sends `streamPending` `consent` as it does so. When the person
refuses, the stream is `rejected` / `declined`. Start-up has 60 seconds in all, then `rejected` /
`timeout`.

When Android stops the projection, every stream that uses it ends with an end packet
`capture-lost`.

## Screen stream

The first line asks for the phone's screen:

```json
{"t":"screen","pcId":"7f3c…","token":"<base64>","maxSize":1920,"fps":60,"bitrate":8000000,"control":true,"keepAlive":true}
```

| Field | Meaning |
| :--- | :--- |
| `maxSize` | Required. The longest side of the picture in pixels |
| `fps` | Required. The highest frame rate wanted |
| `bitrate` | Required. The encoder's bitrate in bits per second |
| `control` | Optional, `false` when left out. Ask the phone to act on control lines |
| `keepAlive` | Optional, `false` when left out. Allow the phone to send keepalive packets during idle periods |

With `keepAlive: true`, the phone checks for idle video output every five seconds and may send
a packet with `flags` 16, `pts` 0 and `length` 0. The PC reads it without passing it to the decoder.

Duet for Windows always asks for control, and takes the rest from the shared settings: `maxSize`
is `screen.size` (8192 for `native`); `fps` is `screen.fps`, or for `auto` the refresh rate of the
monitor under the mouse, kept between 30 and 120; and `bitrate` is 4, 8, 14 or 20 Mbit/s for 1280,
1920, 2560 or native, scaled by `fps` / 60 (at least 0.5) and by 0.5, 1 or 2 for `screen.quality`,
kept between 1 and 50 Mbit/s. A change to any of these settings restarts a running stream.

The phone takes its display's full size and scales it down, keeping the aspect ratio, until the
longest side is at most `maxSize`; it never scales up. Each side is then rounded down to a multiple
of the encoder's size alignment, and at least 2, so both are even. The frame rate is the lower of
`fps` and the display's highest refresh rate at its current resolution. When the encoder does not
support the size, the phone answers `rejected` / `unavailable`.

With `phone.bankingSafe` set to true, the phone enables its accessibility service only for a
screen session whose request has `control: true`, and only with the `WRITE_SECURE_SETTINGS` grant.
Without that grant the stream can still show the screen. When the setting is false, a person can
also enable the service in Android Accessibility settings, and the phone can keep it on for
automatic clipboard sync. When the phone enables the service for a stream, it waits up to
3 seconds for it to start, or up to 10 seconds when Safe for banking apps had hidden the service. The phone disables a service it enabled when the link stops or the
service is no longer needed. Then the phone answers:

```json
{"t":"streamReady","codec":"h264","width":886,"height":1920,"fps":60,"control":true,"displayRefresh":120}
```

`displayRefresh` is the display's highest refresh rate at its current resolution, so the PC can
show what the phone could deliver. `control` is true when the first line asked for control and
the control service is on at that moment. The phone acts on control lines only when the stream
asked for control and the service is active. When banking safety is off, an existing stream that
asked for control can gain it if the service comes up later. Changes to the service show up as
`accessibility` in `grants` on the session. When the stream ends, the phone lifts a finger that is
still down.

The packets are H.264 as for the camera: the codec configuration first with bit 0 set, key frames
with bit 1, a key frame at the start and on `keyframe` and no others, constant bitrate and
low-latency mode where the encoder supports them, no B-frames from Android 10, and `pts` from the
capture's timestamps. The encoder repeats the last frame when the screen has not changed for 100 ms,
so a still screen keeps sending packets and the PC's 15-second timeout holds.

When the display changes size, for example when the phone turns, the phone works out the new size
and, if it differs, starts a new encoder on the same connection. The next packets are a codec
configuration with the new size, then the new encoder's frames; no second `streamReady` follows.
When the encoder does not support the new size, the stream ends with `capture-lost`.

Control lines, PC to phone. `x` and `y` are finite fractions of the picture from 0 to 1, from the
top-left corner; the phone maps them to its display and keeps them on it. A line with a value out
of range is ignored, and the phone drops control lines while more than 128 are waiting.

| Line | Meaning |
| :--- | :--- |
| `{"t":"pointer","action":"down","x":0.5,"y":0.5}` | One finger. `action`: `down`, `move`, `up` or `cancel` (which lifts the finger like `up`). With no finger down, and after a `scroll`, `move`, `up` and `cancel` are ignored |
| `{"t":"scroll","x":0.5,"y":0.5,"dx":0,"dy":1}` | Wheel notches at `x`, `y`; `dx` and `dy` are optional (0), finite, between -100 and 100, and may be fractions. The phone makes one 200 ms swipe from `x`, `y`, a tenth of the display's height per notch of `dy` and a tenth of its width per notch of `dx`, kept on the display. Positive `dy` moves the finger down, showing what is above, as a wheel turned away from you does; positive `dx` moves it left, showing what is to the right |
| `{"t":"key","key":"back"}` | A key, at most 32 characters; see below |
| `{"t":"text","value":"abc"}` | Text for the focused field, at most 1000 characters (longer lines are dropped). From Android 13 the phone commits it through its input connection; before, it appends it to the focused editable field's text |

| `key` | Effect |
| :--- | :--- |
| `back`, `home`, `recents`, `notifications` | Android's global actions |
| `lock` | Locks the screen, from Android 9 |
| `wake` | Turns the screen on for a moment |
| `enter`, `backspace`, `delete`, `tab`, `escape`, `left`, `right`, `up`, `down` | From Android 13, a key press sent to the focused field. Before Android 13 only two work: `enter` runs the field's action from Android 11, and `backspace` removes the last character of the focused field |
| `copy`, `cut`, `paste` | Copy, cut or paste in the focused field: through the input connection from Android 13, through the field's accessibility action before. After `copy` or `cut`, the phone sends its clipboard to the PC (see Clipboard) |

Duet for Windows sends `keyframe` when its mirror window's decoder waits for a key frame. For
Ctrl+V in the mirror window it first sends its clipboard to the phone as a manual clip, in every
mode and even if it sent the same text before, then `paste`; Ctrl+C and Ctrl+X send `copy` and `cut`.

## PC screen stream

The PC's screen on the phone. It is the one stream that carries media from the PC to the phone. It
is opened only for a `pcScreenRequest` with `on: true`, never by the phone's own first line, and it
is session-bound: the phone accepts it only for the live request of its current authenticated
session (a wrong request, monitor or limit gets `rejected` / `unavailable`, no session
`rejected` / `no-session`, a route that cannot carry streams `rejected` / `needs-stream-route`).

The PC does not open it until the switch `enabled` is on and the PC is unlocked (or `elevated` is
reported, see Lock screen and administrator prompts), and it never starts capturing before the
phone has answered `streamReady`. The first line, from the PC:

```json
{"t":"pcScreen","pcId":"7f3c…","token":"<base64>","request":7,"monitor":"\\\\.\\DISPLAY1","codec":"h264","width":1920,"height":1080,"fps":30,"bitrate":4000000}
```

`request` and `monitor` repeat the phone's request exactly. The PC applies `pcScreen.size`,
`pcScreen.fps` and `pcScreen.quality` (the same presets and bitrate rule as the screen stream,
with `auto` fps being the selected monitor's refresh rate) and never exceeds the request's
`maxSize` (longest side) or `maxFps`. `width` and `height` are even, at most 3840, and keep the
monitor's aspect ratio. The phone answers `{"t":"streamReady"}` or `rejected` with a reason, and
closes.

For a request with more than one entry in `monitors`, the first line also carries `monitors`, the
same ids in the same order, and the picture is the rectangle around those monitors on
the Windows desktop, each monitor in its place and the rest black. `pcScreen.size` then applies to
the largest of those monitors, so the picture's longest side is the preset times the rectangle's
longest side divided by that monitor's, still at most 3840 and the request's `maxSize`; `auto` fps
is the highest refresh rate among them; and the bitrate is multiplied by the monitors' combined
area divided by the largest one's. The phone works out where each monitor lies in the picture from
`x`, `y`, `width` and `height` in `pcScreenState`. A phone that leaves out `monitors`, and a PC
that does not report `multi`, use one monitor as before.

After `streamReady`, PC to phone carries packets in the format of the Streams section: the
codec configuration with Annex B SPS and PPS, a key frame right after it, then one Annex B access
unit per packet, no B-frames. The PC sends a codec configuration followed by a key frame again
whenever it drops frames or the phone sends `keyframe`, and otherwise a key frame every ten
seconds. While the picture does not change the PC
repeats the last frame at least once a second, so the phone's 15-second silence timeout holds. The
PC ends the view with an end packet whose payload is the reason (`stopped-on-pc`, `disabled`,
`locked`, `secure-desktop`, `monitor-lost`, `connection-lost`, `timeout` or `unavailable`) and
closes. End of file or `connection-lost` starts recovery if the stream was accepted and the viewer
is still in the foreground. The viewer keeps the last picture and attempts a fresh request every
two seconds, for up to 30 seconds, when the same paired PC has a control session and offers the
display. An explicit disconnect, unpair or any other end reason ends the session. Recovery and
display or quality changes use fresh request IDs.

Trackpad mode draws the cursor on the phone. The phone stores `pcScreen.trackpad` locally, with
Trackpad as the default and Touch when it is false. This preference is sent as a `cursor` line
when the stream starts and when the mode changes. With `local: true`, the PC suppresses its cursor
composition and sends the current cursor shape and subsequent changes as packets. A shape packet
has flags `8`, PTS `0`, and a payload of four unsigned, big-endian, 16-bit values for width, height,
hotspot X and hotspot Y, followed by exactly width × height × 4 bytes of straight-alpha BGRA in row
order. Both dimensions are 1 to 128 and the hotspot lies inside the bitmap. The phone ignores
invalid shapes and handles valid shapes independently of video decoding. With `local: false`,
the PC composites its cursor as it does before receiving any cursor line.

On this stream `streamReady` is the phone's only JSON line before the media: PC to phone carries
binary packets, and phone to PC carries JSON lines for the rest of the connection's life, so a PC
reader must not assume `streamReady` is the last line the phone writes.

Phone to PC carries JSON lines after `streamReady`, only on this connection; the connection
identifies the session, and nothing from the phone can turn the switch on. A line longer than 4096
bytes ends the view, and so does a sustained rate above about 180 lines a second. Malformed or
out-of-range lines are ignored.

| Line | Meaning |
| :--- | :--- |
| `{"t":"keyframe"}` | Send a codec configuration and a key frame |
| `{"t":"cursor","local":true}` | Choose local cursor rendering in Trackpad mode. Touch mode sends `false` |
| `{"t":"pointer","action":"down","button":"left","x":0.44,"y":0.71}` | Actions are `down`, `move`, `up` and `cancel`. Buttons are `left`, `right` and `middle`. A click is a down/up pair. `x` and `y` are fractions of the picture (the selected monitor, or the rectangle around all requested monitors) from 0 to 1, starting at the top-left. Trackpad mode sends the local cursor position. The PC limits moves to 120 per second and `cancel` releases every button it holds |
| `{"t":"scroll","x":0.44,"y":0.71,"dx":0.25,"dy":-0.5}` | Wheel detents at `x`, `y`. The PC clamps each axis to -10 to 10, converts detents to Windows wheel units at 120 per detent, and carries sub-unit remainders. Windows receives whole detents and any remaining wheel units separately. Positive `dy` corresponds to fingers moving up and a negative Windows wheel delta. Positive `dx` corresponds to fingers moving left and a positive horizontal wheel delta |
| `{"t":"key","key":"tab","modifiers":["alt"]}` | One press and release, with the `modifiers` held for that key only. Allowed keys are `a` to `z`, `0` to `9`, `f1` to `f12`, `escape`, `tab`, `enter`, `backspace`, `space`, `left`, `up`, `right`, `down`, `delete`, `insert`, `home`, `end`, `pageup`, `pagedown`, `printscreen`, `ctrl`, `alt`, `shift`, `win`, `capslock`, `numlock`, `scrolllock`, `pause`, `menu`, `minus`, `equals`, `leftbracket`, `rightbracket`, `backslash`, `semicolon`, `apostrophe`, `comma`, `period`, `slash` and `grave`. Modifiers are `ctrl`, `alt`, `shift` and `win`, without repeats |
| `{"t":"text","value":"Hello"}` | Typed text, 1 to 256 characters, no control characters |
| `{"t":"sas"}` | Ctrl+Alt+Del. Only a PC that reports `elevated` acts on it, at most once a second, and only while this stream is running. Any other PC ignores it |

The PC ends the stream at once, and releases every held button and key, when Stop is pressed on
either side, the switch is turned off, the stream or the main session ends or is replaced, the PC
is unpaired from the phone, the PC locks or goes to sleep, a secure desktop (the lock screen or a
UAC prompt) takes over, or a monitor in the picture is lost or changes. This does not depend on `link.stopOnLock`.
While it runs the PC shows an always-on-top indicator "<phone name> is viewing this PC" with a Stop
button, shown before the first frame is captured. Windows input is refused while the secure desktop
is active. A PC that reports `elevated` differs only in that locking the PC, the lock screen and
administrator prompts do not end the stream (sleep still does).

### Lock screen and administrator prompts

A second PC-only switch under "Allow this phone to view and control this PC", "Also at the lock
screen and administrator prompts", is off by default and changes nothing on the wire except
`elevated` in `pcScreenState` and the `sas` line. Turning it on or off asks Windows for one
administrator approval (`DuetService.exe --enable` and `--disable`, run elevated by Duet.exe); the
phone cannot change it. While it is on, another program running under your Windows account, or
anyone who controls your paired phone, could use Duet to get administrator rights on this PC, so the
PC page says to turn it on only on a PC you trust. The switch and this warning stay visible, and the
switch can be turned off, for as long as the service is enabled, even when "Allow this phone to view
and control this PC" is off. A `Duet.exe` that is not in the console session (Remote Desktop), or a
service that is not running, behaves as with the switch off: an ordinary session that reports no
`elevated` and ends when the PC locks.

Three processes take part, all on the PC and only over local named pipes (`PIPE_REJECT_REMOTE_CLIENTS`,
explicit security descriptors with a medium mandatory label that keeps lower integrity processes
out, no network). The service and the helper take the caller's user, session and integrity from the
pipe client's token and require the caller to be the console session's user:

- `Duet.exe` keeps the phone link and every input rule (bounds, rates, allowlists, stop conditions).
- `DuetService.exe`, the `DuetHost` service as SYSTEM, serves `\\.\pipe\ProjectGraphite.Duet.Host`
  and does nothing else. It serves only while the switch is on, to a caller that is the installed
  `Duet.exe` in the active console session at medium integrity or above, checked on every
  connection. The client sends one byte, `1` (open), and gets 36 bytes: the helper's process id
  (4 bytes, little endian) and a random 32 digit hex nonce. The helper runs as SYSTEM in the console
  session. The pipe then stays open for the whole view; byte `2` asks for Ctrl+Alt+Del (`SendSAS`),
  at most once a second (across connections) and only while the helper is streaming, which it
  signals through an event only the service and the helper can open. The helper raises the event
  when a picture has been written to the video pipe, and lowers it when the video ends or when no
  picture can be sent because the desktop has no notice. Closing the pipe, a change of the console
  session, switching the feature off or stopping the service ends the helper.
- `DuetDesktopHost.exe`, started by the service from its own install directory with the fixed
  arguments `--desktop <nonce>`, serves two pipes named `ProjectGraphite.Duet.Desktop.<session>.<nonce>`
  (commands, both directions) and `...<nonce>.Video` (packets, helper to Duet.exe), open only to the
  signed-in user and checked again as above. A command is a type byte, a 16-bit little endian length
  of at most 1024 and the payload: `1` start (width, height, fps, bitrate as 32-bit integers, the
  display name as 32 and the phone name as 64 UTF-16 units, then up to seven more display names of
  32 UTF-16 units each for a picture of several displays, bounded as `DuetDesktopStart` bounds
  them), `2` pointer (x and y as doubles in 0 to 1, button 0 to 3, action -1 move, 0 up or 1 down,
  wheel units dx and dy within 1200), `3` key (a key and up to four modifiers from Duet's
  allowlist), `4` text (1 to 256 UTF-16 units, no control characters), `5` release all, `6` key frame,
  `7` local cursor (one byte). The video pipe carries the packets of the Streams section, and an end
  packet (flag `4`) whose one payload byte is `0` unavailable, `1` monitor lost, `2` console
  session changed, `3` timeout or `4` no notice could be shown. Duet.exe maps them to `unavailable`,
  `monitor-lost`, `locked`, `timeout` and `secure-desktop`.

The helper captures whichever desktop has the input (the normal desktop, the lock screen or an
administrator prompt) and, after a switch, sends a new codec configuration and a key frame and
releases any held button. On every desktop except the normal one it draws a small always-on-top
notice "<phone name> is viewing this PC", with no button, and sends no picture of such a desktop
unless that notice is shown, and refuses every input command except release while the input desktop
is not the normal one and that notice is not shown. Every 20 ms it re-asserts the notice as topmost
and checks that it still exists, is visible and is not cloaked; if any check fails, the notice cannot
be drawn or Windows will not let the helper follow the desktop, it ends with `4`. The phone name is
drawn without control and invisible formatting characters.

The service sets `SoftwareSASGeneration` in `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System`
(1, or 3 if it was 2) only if Ctrl+Alt+Del from a service is not already allowed, records what it
changed under `HKLM\SOFTWARE\ProjectGraphite\Duet`, and `--disable` and uninstall restore the old
value only if nothing else changed it since. Uninstall deletes the records only when the old value
was restored (or needed no restore); otherwise it keeps them and reports failure.

## PC audio stream

The PC's sound on the phone while viewing the PC's screen. It has no separate permission or feature
page: it is allowed exactly when PC screen is allowed (`enabled`), runs only while a PC screen
session is on with that phone (`pcScreenState` `state` is `on` and the viewing indicator is showing;
an earlier request is refused with `no-session`). It is opened only for a
`pcAudioRequest` with `on: true` and uses the same session-binding rules as `pcScreen`. On the Away
route it opens through `awayPipe` with `"for":"pcAudio"`.

The PC never starts capturing before the phone answers `streamReady`. During capture, Windows mutes
the captured playback endpoint and restores its prior mute state when capture ends or moves to another
endpoint. WASAPI loopback takes audio before that endpoint mute. The first line, from the PC:

```json
{"t":"pcAudio","pcId":"7f3c…","token":"<base64>","request":3,"codec":"aac","sampleRate":48000,"channels":2,"bitrate":128000}
```

`codec` is always `aac`: AAC-LC at 128 kbit/s on Wi-Fi and 96 kbit/s on Away, sent as a
`CODEC_CONFIG` packet with `flags` 1 carrying the 2-byte ISO/IEC 14496-3 AudioSpecificConfig,
followed by raw AAC access units of 1,024 samples with `flags` 0 and no ADTS header. Phones also
accept `codec` `pcm` (48 kHz signed 16-bit little-endian stereo PCM, 10 ms / 1,920 bytes per packet,
`flags` 0, no `bitrate` field), which PCs before 2.13.0 sent on Wi-Fi. The phone
answers `{"t":"streamReady"}` or `{"t":"rejected","reason":"…"}` and closes.

After `streamReady`, PC to phone carries binary packets with the 13-byte header of the Streams
section. Both `pcScreen` and `pcAudio` take `pts` in microseconds from the PC's shared monotonic
`QueryPerformanceCounter` clock so the phone can keep sound and picture in step. While nothing plays
on the PC, the PC emits silence frames so timestamps keep advancing and the 15-second stream timeout
does not trip. The phone sends no control lines on the `pcAudio` stream.

The PC refuses to start `pcAudio` — and stops an active `pcAudio` stream with reason `busy` — while
the phone-to-PC `audio` feature is active, preventing an echo loop. The PC ends `pcAudio` with an
end packet (`flags` 4, `pts` 0, UTF-8 reason payload) on every condition that ends `pcScreen`
(`stopped-on-pc`, `disabled`, `locked`, `secure-desktop`, `monitor-lost`, `connection-lost`,
`timeout` or `unavailable`), on `pcAudioRequest` with `on: false`, on echo (`busy`), or on audio
capture failure (`capture-lost`). Ending `pcAudio` by itself never ends the `pcScreen` picture. When the PC reports `elevated`, sound is still captured by `Duet.exe` (the helper captures only the picture), keeps playing when the PC locks, because the session continues, and ends with the session, including when the helper ends it or the PC sleeps.

## Audio stream

The first line carries the credentials and the formats the PC can play, most wanted first; the
phone ignores any other field:

```json
{"t":"audio","pcId":"7f3c…","token":"<base64>","codecs":["aac","pcm"]}
```

Audio streams need Android 10; on older phones the answer is `rejected` / `unavailable`. To start,
the phone first needs the record-audio permission: without it, it sends `streamPending`
`permission` and shows a notification, "Allow audio for your PC", that opens Duet, which asks for
it, and it checks again whenever Duet's screen comes to the front. Then it obtains the screen
capture (see Sharing the screen and audio), within the same 60 seconds. Then it answers:

```json
{"t":"streamReady","codec":"aac","sampleRate":48000,"channels":2}
```

When `codecs` contains `aac`, the phone answers `codec` `aac` and sends AAC-LC at 128 kbit/s: a
`CODEC_CONFIG` packet with `flags` 1 carrying the AudioSpecificConfig, then raw AAC access units of
1,024 samples with `flags` 0 and no ADTS header. Without it, as from PCs before 2.13.0, the phone
answers `codec` `pcm`, and every packet has `flags` 0 and 1,920 bytes of payload: 10 ms of signed
16-bit little-endian PCM at 48 kHz, two interleaved channels. `pts` starts at the phone's monotonic
clock in microseconds and grows by 10,000 per 10 ms captured. The phone captures what other apps
play as media, games or unknown usage; Android leaves out apps that do not allow their audio to be
captured. The stream ends with `capture-lost` when the capture stops delivering sound or Android
stops the projection, and with `silent` after 5 minutes in which nothing played.

The phone has a setting to silence itself while the PC plays, on by default. When it is on, the
phone sets its media volume to 0 once it has the screen capture and, when the stream ends, puts the
old volume back if the volume is still 0. Nothing about it travels over the protocol.

## Audio over Wi-Fi with scrcpy

With `audio.over` set to `scrcpy`, the PC uses the same authenticated wireless debugging exchange
as wireless screen mirroring. It starts the bundled scrcpy with audio forwarding only and targets
a 50 ms buffer for raw PCM playback. The PC sends `audioState` `connecting` before the exchange and
`on` with `via: "scrcpy"` once the Windows audio session is ready. `audio.playbackVolume` controls
that session. Stop or disconnect ends the scrcpy process, releases wireless debugging and returns
audio to `idle`. An active scrcpy mirror and audio-only scrcpy use the same connection exclusively.
Android 11 or later and the Hands-free extras grant are required.

## Audio over Bluetooth

When audio is set to Bluetooth, the session uses Bluetooth, or Automatic can use a paired device,
the PC opens a Bluetooth audio connection to the phone as an A2DP sink (Windows
`AudioPlaybackConnection`), and the phone routes its media sound to the PC the way it would to a
speaker. Nothing in the Duet protocol carries the audio.

1. The PC sends `audioState` `connecting`.
2. The PC opens the audio connection to the phone Windows has paired. If that fails (no radio,
   Bluetooth off, the phone not paired with this PC, or the phone refusing media audio) it sends
   `idle` with `error` `bluetooth-unavailable`, or opens a Wi-Fi audio stream in Automatic mode
   when the current route supports streaming.
3. The PC sends `{"t":"audioState","state":"on","via":"bluetooth"}`, and `idle` when it closes the
   connection or the phone drops it.

## One-time grants

Three things Android keeps from normal apps can be granted to Duet once, over a USB cable with USB
debugging on. Duet for Windows runs, with its own adb (`engine\adb.exe`, on server port 5038 so it
does not disturb an adb server a developer runs on the default port):

```text
adb -s <serial> shell appops set com.projectgraphite.duet PROJECT_MEDIA allow
adb -s <serial> shell appops set com.projectgraphite.duet SYSTEM_ALERT_WINDOW allow
adb -s <serial> shell pm grant com.projectgraphite.duet android.permission.WRITE_SECURE_SETTINGS
adb -s <serial> shell appops set com.projectgraphite.duet REQUEST_INSTALL_PACKAGES allow
adb -s <serial> shell cmd notification allow_dnd com.projectgraphite.duet
adb -s <serial> shell appops set com.projectgraphite.duet MANAGE_EXTERNAL_STORAGE allow
```

It finds the phone among `adb devices -l` by its model, runs the commands in that order with 10
seconds each, stops at the first one that prints anything, and sends `checkGrants` when all three
succeeded. The last three are optional: they run after the first three, each on its own, and their
outcome does not fail the setup.

| Field in `grants` | Grant | How the phone checks | What it unlocks |
| :--- | :--- | :--- | :--- |
| `projectMedia` | `PROJECT_MEDIA` | The app-op `android:project_media` is allowed for Duet | No `consent` step when the screen or audio starts |
| `overlay` | `SYSTEM_ALERT_WINDOW` | `Settings.canDrawOverlays` | Duet may start its activities from the background, so the screen, audio and camera start without a tap. The person can also allow this in Android settings (Display over other apps) |
| `secureSettings` | `WRITE_SECURE_SETTINGS` | `checkSelfPermission` | The phone switches its control service on for a screen stream with `control` and off when it ends |
| `installUpdates` (optional) | `REQUEST_INSTALL_PACKAGES` app-op | `canRequestPackageInstalls` | The phone installs app updates from the PC without a trip to "Install unknown apps" |
| `dndAccess` (optional) | `cmd notification allow_dnd com.projectgraphite.duet` | `isNotificationPolicyAccessGranted` | Do Not Disturb follows the PC without a trip to settings |
| `allFiles` (optional) | `MANAGE_EXTERNAL_STORAGE` app-op | `Environment.isExternalStorageManager` | The PC can browse the phone's storage without a trip to settings |

Two more fields are not grants. `accessibility` says whether Duet's control service is running.
`legacyWireless` is true when the phone holds `WRITE_SECURE_SETTINGS` but lacks `PROJECT_MEDIA` or
the overlay permission (see Wireless debugging migration).

The phone sends `grants` at session start, in answer to `checkGrants`, and whenever a value
changes. It notices a change when either app-op changes (it watches both), when its control service
starts or stops, and when Duet's screen comes to the front.

Duet for Windows remembers each phone that reported all three grants. When such a phone later
reports one missing, for example after an update reset it, the PC tells its user once which one and
offers the setup again.

## Wireless debugging migration

Duet 1.0 and 1.1 streamed through wireless debugging and gave the phone app
`WRITE_SECURE_SETTINGS`. Such a phone can receive the two app-ops without a cable, once:

1. The phone reports `"legacyWireless": true` in `grants`.
2. On that, at most once per session and never on a Bluetooth session, the PC sends
   `{"t":"enableWirelessDebugging"}` and waits up to 15 seconds for an `adb` message.
3. Unless `legacyWireless` is true when the message arrives and the session is not over Bluetooth,
   the phone answers `{"t":"adb","tlsPort":null}` at once. Otherwise it switches wireless debugging
   on if it is off (only that setting, never Developer options or USB debugging), looks for its own
   `_adb-tls-connect._tcp` service on one of its own IPv4 addresses for up to 10 seconds, and
   answers `{"t":"adb","tlsPort":37411}` with the port, or `null` when it found none.
4. With a port, the PC runs `adb connect <address>:<port>` against the session's address. When adb
   reports it is connected, the PC runs the two `appops` commands above over that connection, then
   `adb disconnect`. This only connects when the PC's adb was paired with the phone's wireless
   debugging before.
5. Whatever happened, the PC then sends `{"t":"disableWirelessDebugging"}` and `checkGrants`.

The phone switches wireless debugging off again, but only if it switched it on, on
`disableWirelessDebugging`, 60 seconds after the first `enableWirelessDebugging` (a repeated one
does not extend that), when the session ends, and when its service stops. A failure is silent and
leaves the setup over a USB cable.

## Beacon extension

Beacon is a separate app that tracks agent sessions on the PC. With the extension on, Duet for Windows
sends a reduced view of Beacon to the paired phone over the session, on Wi-Fi, Bluetooth or Away. It is
off by default and only the PC's person can switch it on, under Settings › Extensions; the phone
cannot. Duet for Windows talks to Beacon only through Beacon's local control pipe, with the token
Beacon writes to `%LOCALAPPDATA%\Beacon\endpoint`; it never sends or logs that token.

Of Beacon's requests, the PC uses only `subscribe`, `decide` (with `allow`, `deny`, `deny_and_stop`
and `answer`), `queue_prompt`, `acknowledge` and `detail`. Nothing else the phone sends can reach
Beacon.

Phone to PC:

| Message | Meaning |
| :--- | :--- |
| `{"t":"beaconWatch","on":true}` | Start or stop sending updates. The phone watches while its Agents page is open or it notifies about agents, and sends `false` otherwise |
| `{"t":"beaconDecide","request":7,"id":12,"decision":"deny","message":"…"}` | Answer a pending request. `decision`: `allow`, `deny`, `denyAndStop` or `answer`. `message` (optional, at most 2,000 characters) goes with `deny` and `denyAndStop`. `answer` needs `answers`, an object from each question's text to the chosen option's label (at most 2,000 characters each) |
| `{"t":"beaconPrompt","request":8,"sessionId":"…","text":"…"}` | Send a prompt to a session; `text` is not blank and at most 8,000 characters |
| `{"t":"beaconAck","sessionId":"…"}` | Acknowledge a session. No answer |
| `{"t":"beaconDetail","request":9,"sessionId":"…"}` | Ask for a session's detail |

Every message with a `request` number gets exactly one `beaconResult`; messages without one get
none.

PC to phone:

```json
{"t":"beacon","available":true,"sessions":[{"id":"…","provider":"claude","title":"…","project":"…","state":"needs_permission","activity":"…","lastMessage":"…","canWake":true,"canPrompt":true}],"pending":[{"id":12,"sessionId":"…","kind":"tool","tool":"Bash","preview":"…","cwd":"…","expiresMs":1795000000000}]}
{"t":"beacon","available":false,"reason":"not-running"}
{"t":"beaconResult","request":7,"ok":false,"error":"unknown"}
```

`beacon` comes after every change while the phone watches, at most twice a second and only when it
differs from the last one, and once after `welcome`. With `available:false`, `reason` is `off`,
`not-installed` or `not-running`. A pending request's `kind` is `tool`, `question` or `plan`;
questions carry `questions`, each with `question`, `options` and `multi`, and plans carry `plan`.
Sessions can include `provider`, `model`, `canPrompt`, `dismissed`, `tasksCreated` and `tasksCompleted`.
Older snapshots without `provider` are treated as Claude Code. `canPrompt` describes whether the
current provider and session state accept a prompt. Dismissed sessions are included only when they
have a pending request.
Fields Beacon leaves empty are left out. The PC caps what it sends: 50 sessions and 50 pending
requests; 1 KiB for titles, projects, activities, previews, folders and question texts; 16 KiB for
a last message; 256 bytes for tool names and option labels; 8 questions with 12 options each; and
64 KiB for a pending request with its plan.

`beaconResult` carries `ok` and, on failure, `error`. The PC's own errors are `off`,
`not-installed`, `not-running`, `unknown` (no such pending request or session), `invalid` (a
missing id, a message or answer that is too long or does not match the question, or a blank or too
long prompt), `not-allowed` (an unknown decision) and `prompt-unavailable`. Other errors are Beacon's
own, cut to 1 KiB. A
successful `beaconDetail` also carries `lastMessage` (up to 16 KiB) and the session's last 100
`steps`, each with `kind`, `label` (up to 512 bytes), `status` and `durationMs`. It may include up to
100 `tasks`, each with `subject` (up to 512 bytes) and `done`.

On the phone, notifications for a pending request offer Allow and Deny only behind the phone's
unlock; questions open the app instead.

## Wireless scrcpy

When `screen.method` is `"scrcpy"` (allowed only on a Wi-Fi session while the phone holds `WRITE_SECURE_SETTINGS`), "Show phone screen" on either device mirrors and controls the phone with the bundled scrcpy over Android's wireless debugging instead of Duet's screen stream and accessibility service ("Safe for banking apps" does not limit it). The PC can also be set to show the phone's screen over a USB cable (see USB mirroring). That choice belongs to the PC alone and is not part of `screen.method`; while it is chosen the PC's own "Show phone screen" uses the cable, and a `screenRequest` from the phone switches the PC back to the stored wireless method. The steps below are the wireless method:

1. The PC sends `{"t":"screenState","state":"connecting"}` and `{"t":"wirelessDebugging","on":true,"id":"<new id>"}` on the paired PC's authenticated Wi-Fi session.
2. Only while that authenticated session is active, the phone checks `WRITE_SECURE_SETTINGS` and that the session runs over Wi-Fi. It persists the current values of `Settings.Global.DEVELOPMENT_SETTINGS_ENABLED`, `ADB_ENABLED` and `adb_wifi_enabled` before changing any of them, turns on what is off, waits up to 10 seconds for its own `_adb-tls-connect._tcp` service on a local IPv4 address, and answers `{"t":"wirelessDebuggingState","id":"<the request id>","on":true,"port":37123}` or `{"t":"wirelessDebuggingState","id":"<the request id>","on":false,"error":"<reason>"}` with `needs-extras`, `needs-wifi`, `network-not-allowed` (the phone also shows the instruction to allow wireless debugging on this Wi-Fi network once) or `unavailable`. The phone changes nothing until it has durably stored the original values, and ties the work to the session that asked: if that session is replaced first, the request is dropped and nothing is answered. On any failure it restores the three settings immediately, and it keeps the stored values until it has read all three back as restored (it tries again at the next start-up, link start or connection). After `network-not-allowed` it keeps the stored values for 10 minutes and undoes a late approval of Android's dialog. A setting that was on before and that the user switched off during the mirror stays off. The older `enableWirelessDebugging` migration uses the same stored values and changes only `adb_wifi_enabled`: it records and restores only that setting, and a setting the mirror records later is read at that time, so the two never record each other's temporary changes.
3. The PC runs its bundled `adb connect <phone address>:<port>` (on adb server port 5038, with `ADB_SERVER_SOCKET` removed, `ADB` set to the bundled adb for scrcpy and `ADB_MDNS_AUTO_CONNECT=none`) and checks authorisation. If adb reports the PC is not authorised, the PC disconnects, sends `{"t":"wirelessDebugging","on":false,"id":"<the request id>"}`, reports `screenState` `idle` with `error` `not-authorised`, and tells its user "Connect the USB cable once to allow this PC".
4. Otherwise the PC launches its bundled scrcpy against that serial with the USB mirroring options plus `--max-size` (omitted for `native`), `--max-fps` and `--video-bit-rate` from `screen.size`, `screen.fps` and `screen.quality`, and sends `{"t":"screenState","state":"on","via":"scrcpy"}`. Both apps show "Showing with scrcpy" with Stop.
5. When the scrcpy window closes, on Stop, on disconnect, on PC lock or sleep when `link.stopOnLock` is on, or on exit, the PC kills scrcpy if running, runs `adb disconnect <serial>`, sends `{"t":"wirelessDebugging","on":false,"id":"<the request id>"}`, and sends `screenState` `idle`. The phone restores `adb_wifi_enabled`, `ADB_ENABLED` and `DEVELOPMENT_SETTINGS_ENABLED` to their remembered values and clears the saved snapshot.
6. If the session ends without `{"t":"wirelessDebugging","on":false}`, the phone restores the three settings after a 60-second grace (or sooner if the PC reconnects and reports `screenState` `idle`, reconnects on a non-Wi-Fi route, or another PC connects). The phone also restores immediately when the link stops and at start-up if a previous process left them changed.

## USB mirroring

Duet for Windows can also mirror the phone with sound over a USB cable with USB debugging on, using
a bundled scrcpy 5.0.1 and its own adb. That runs entirely through adb, sends nothing to Duet on the
phone and is not part of this protocol.

## Phone Link features (2.0)

Built on the phone in 2.0. Every request from the PC carries a `request` number that the answer
repeats. The phone checks and caps everything the PC sends and answers an empty list or an `error`
when Android's permission for that module is missing; the first such request shows the
permission prompt on the phone, with one sentence of why.

Every transfer connection (`fileGet`, `filePut`, `appUpdateGet`, `mediaGet`, `fsGet`, `fsPut`) is
refused with `{"t":"rejected","reason":"disconnected"}` or `"no-session"` unless that PC has the current
session. Transfers use Wi-Fi, Bluetooth or Away pipes. The update transfer `appUpdateGet` uses Wi-Fi
or Bluetooth. The phone drops and logs any message of its own that would not fit on one line.

Transfers that return bytes (`mediaGet`, `fsGet`) answer with one JSON line `{"size":N,"mime":"…"}`
or `{"error":"…"}`, then exactly `size` bytes. Caps: thumbnails 256 KiB (JPEG, 256 px), full images
and MMS parts 64 MiB, storage files and full videos 4 GiB. The PC can close a preview transfer
after cancellation or after reading a 256 KiB text prefix. This uses the same transfer messages.

### Notifications

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| phone to PC | `notification` (`title` at most 512 characters, `text` 4,096, `app` 200) gains `actions` `[{"id":"0","title":"Reply","reply":true}]` (at most 3, titles at most 40 characters), `icon` (the package name) and `conversation` (bool) | |
| phone to PC | `{"t":"appIcon","package":"…","png":"<base64, 96 px, at most 32 KiB>"}` | Once per package and session, before that package's first notification |
| PC to phone | `{"t":"notificationAction","key":"…","action":"<id>","text":"…"}` | Runs the action; `text` (at most 2,000 characters) answers a reply action |
| PC to phone | `{"t":"notificationDismiss","key":"…"}` | Dismisses it on the phone, which then sends `notificationRemoved` as for any removal |
| PC to phone | `{"t":"notificationApps","apps":{"<package>":"off"\|"feed"\|"banner"}}` | The PC's per-app filter, sent at session start and on change. The phone keeps it and sends nothing for `"off"` packages; `feed` and `banner` are the PC's own presentation |

The filter is a message, not a shared setting, because shared settings carry one value each. The phone keeps the last filter and applies it to removals too, so a muted app is never named.

### Do Not Disturb and status

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| shared setting | `phone.dnd` (phone): `"off"`, `"priority"`, `"alarms"`, `"silent"` | Set from either side with `setSetting`; follows changes made on the phone. Needs Do Not Disturb access, reported as `dndAccess` in `grants` |
| phone to PC | `{"t":"phoneStatus","battery":N,"charging":true,"wifi":0-4,"signal":0-4,"network":"wifi\|cellular\|none","bluetooth":true}` | At session start and on change |

### Media

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| phone to PC | `{"t":"nowPlaying","app":"…","title":"…","artist":"…","album":"…","durationMs":N,"positionMs":N,"playing":true,"art":"<base64 JPEG, 256 px, at most 48 KiB>"}`; `{"t":"nowPlaying"}` alone when nothing plays | At session start and whenever the track or the playback state changes (play, pause, seek). It is not repeated while playing: the PC advances `positionMs` itself while `playing` is true |
| PC to phone | `{"t":"mediaControl","action":"play\|pause\|next\|previous\|seek","positionMs":N}` | |

Needs notification access on the phone.

### Photos

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| PC to phone | `{"t":"photos","request":N,"cursor":"…","limit":N}` | `limit` 1–200, newest first (by date added, then id). `cursor` is the `next` of the previous page; leave it out for the first page |
| phone to PC | `{"t":"photoList","request":N,"items":[{"id":"…","date":ms,"width":N,"height":N,"mime":"…","size":N,"screenshot":false,"kind":"video","durationMs":N}],"next":"…","error":null}` | The list mixes images and videos. `kind` is `image` or `video`. Duet 2.5 omits `kind` and its items are images. Only videos carry `durationMs`. `next` is an opaque cursor, absent on the last page. A bad cursor returns `error: "invalid"`. |
| phone to PC | `{"t":"photoNew","id":"…","screenshot":false,"kind":"video","durationMs":N}` | An image or video was added on the phone. Images can mark `screenshot: true`. Windows refreshes the list after a video announcement to get its MIME type and size. |
| PC to phone | `{"t":"photoDelete","request":N,"id":"…"}` → `{"t":"photoResult","request":N,"ok":true,"error":null,"confirm":true}` | `confirm: true` means Android asks on the phone first (a notification opens its dialog). The PC lists again to see it gone |
| transfer | `{"t":"mediaGet","pcId":"…","token":"…","id":"…","variant":"thumb\|full\|mms"}` | `thumb` returns a JPEG thumbnail for an image or video. `full` transfers the original image or video. `mms` reads an image part by its id from `smsMessages`. |

On Android 13 and later, Photos requests `READ_MEDIA_IMAGES` and `READ_MEDIA_VIDEO` together.
On Android 14 and later, "Allow limited access" uses `READ_MEDIA_VISUAL_USER_SELECTED` for the
photos and videos the person chose.

On Windows, the Photos preview requests `thumb` for an image first and `full` on zoom. Video previews
request `full`. Files previews use `fsGet`. Windows asks before previewing a download over 300 MB
and retains up to 2 GiB of completed previews per phone in least-recently-used order. Larger
previews are temporary. Forgetting the phone clears its preview cache.

### Messages

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| PC to phone | `{"t":"smsThreads","request":N}` → `{"t":"smsThreadList","request":N,"items":[{"threadId":"…","address":"…","name":"…","snippet":"…","date":ms,"unread":N}]}` | At most 50 threads |
| PC to phone | `{"t":"smsThread","request":N,"threadId":"…","cursor":"…"}` → `{"t":"smsMessages","request":N,"threadId":"…","items":[{"id":"…","address":"…","body":"…","date":ms,"sent":true,"parts":[{"id":"…","mime":"image/jpeg"}]}],"next":"…","error":null}` | At most 50, newest first; MMS ids start with `mms` and carry picture `parts`; `next` as for photos |
| PC to phone | `{"t":"smsSend","request":N,"to":"…","text":"…"}` → `{"t":"smsResult","request":N,"ok":true,"error":null}` | `to` is one number or up to 10 separated by `,` or `;`; only `+` and digits after spaces, dashes, dots and brackets are removed. At most 30 messages a minute per session. `error`: `invalid`, `too-many`, `emergency`, `no-access`, `rate-limited`, `not-sent`. Text only; no MMS or RCS. Android's own confirmation for premium short codes still applies |
| phone to PC | `{"t":"smsNew","message":{…as in smsMessages, "id":""…},"threadId":"…","name":"…"}` | On arrival; the id is empty because Android has not stored it yet |

### Calls

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| PC to phone | `{"t":"contacts","request":N,"query":"…"}` → `{"t":"contactList","request":N,"items":[{"name":"…","numbers":["…"]}]}` | At most 50 |
| PC to phone | `{"t":"callLog","request":N,"before":ms}` → `{"t":"callLogList","request":N,"items":[{"number":"…","name":"…","type":"incoming\|outgoing\|missed\|rejected","date":ms,"durationSec":N}]}` | At most 50 |
| PC to phone | `{"t":"call","number":"…"}`, `{"t":"callAnswer"}`, `{"t":"callEnd"}` | The call's sound stays on the phone. Numbers follow the `smsSend` rules; codes with `*` or `#` are refused |
| phone to PC | `{"t":"callState","state":"ringing\|active\|idle","number":"…","name":"…"}` | On change |
| phone to PC | `{"t":"callError","number":"…","error":"invalid\|emergency\|no-access","message":"Call emergency numbers from the phone"}` | When `call` is refused; `message` only for emergency numbers |

### Phone storage

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| PC to phone | `{"t":"fsList","request":N,"path":"/…","limit":500,"cursor":"…"}` → `{"t":"fsListing","request":N,"path":"/…","items":[{"name":"…","dir":true,"size":N,"modified":ms}],"error":null,"next":"…"}` | Folders first; `limit` 1–1,000; `next` is the cursor for the following page |
| PC to phone | `{"t":"fsRename","request":N,"path":"…","name":"…"}`, `{"t":"fsDelete","request":N,"path":"…"}`, `{"t":"fsMkdir","request":N,"path":"…","name":"…"}` → `{"t":"fsResult","request":N,"error":null,"ok":true}` | Delete moves to `/.Duet recycle`; deleting inside it deletes for good |
| transfer | `{"t":"fsGet","pcId":"…","token":"…","path":"…"}`; `{"t":"fsPut","pcId":"…","token":"…","path":"…","size":N}` then bytes, answered `{"t":"fsSaved"}` or `{"t":"rejected","reason":"…"}` | `fsPut` never overwrites (`exists`), needs `size` plus 64 MiB free (`no-space`), and writes to a hidden temporary name until complete |

Paths are relative to shared storage, use `/`, and may not contain `.` or `..` segments, `\`, or
control characters; `Android/data` and `Android/obb` are refused, and nothing under `Android` can be renamed, deleted or created (`protected`). Errors: `no-access`, `invalid`, `protected`, `no-space`,
`not-found`, `exists`, `failed`, `too-large`. Needs "All files access" (Android 11 and later),
reported as `allFiles` in `grants`.

### Clipboard images

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| either | `{"t":"clipboardImage","png":"<base64 PNG>","manual":true,"private":true}` | Follows `clipboard.mode` and carries the same optional flags as text. The whole line must fit in 1 MiB, so the PNG is at most about 760 KiB. Both sides scale down images as needed |

## PC media remote and Open on PC

Both work on the authenticated session on every route, for any paired phone. They need no switch and
no PC screen session.

| Direction | Message | Meaning |
| :--- | :--- | :--- |
| phone to PC | `{"t":"pcMediaKey","key":"playPause"}` | The PC presses that key once, key down then key up. `key` is `playPause`, `next`, `previous`, `volumeUp`, `volumeDown` or `mute`; anything else, including a value that is not text, is ignored. The PC accepts at most 10 keys a second and drops the rest. No answer is sent |
| phone to PC | `{"t":"openUrl","request":4,"url":"https://example.com/page"}` | Open the link in the PC's default browser. `request` is a whole positive number the phone increases for each request; a message without one, or with zero, a negative or a fractional number, is ignored and gets no answer |
| PC to phone | `{"t":"openUrlResult","request":4,"ok":true}` | The link was opened. The PC shows a pop-up "Opened a link from <phone name>" with the host as detail, only while the "Errors and transfers" pop-up kind is on |
| PC to phone | `{"t":"openUrlResult","request":4,"ok":false,"error":"locked"}` | Nothing was opened. `error`: `invalid`, `locked`, `busy` or `failed` |

The PC opens a link only when all of this holds, checked in this order: the URL is text of at most
2048 characters with no control characters, is absolute, uses `http` or `https` and has a host
(otherwise `invalid`); the PC is unlocked, meaning no lock was seen on this session and the
desktop that receives input right now is the interactive one, and a PC that cannot read that
desktop counts as locked (otherwise `locked`); and no link launch was attempted in the last second
(otherwise `busy`). The limit is one launch attempt a second, so a launch that ends in `failed` also
uses the second. It opens the normalised absolute URI, never the raw text. `failed`
means Windows could not start a handler for the link. The PC writes neither the URL nor the key to
its log.
