# Duet protocol, version 1

Duet for Windows (the PC) and Duet for Android (the phone) talk over the local network. The phone
listens; the PC finds it and connects. Every message is one UTF-8 JSON object on one line, ended by
`\n`, at most 1 MiB. Every object has a `t` field naming its type. Unknown types are ignored and
unknown fields are ignored, so either side can add messages later without breaking the other.

## Ports

| Port | Transport | Side that listens |
| :--- | :--- | :--- |
| 47820 | UDP, discovery | phone |
| 47821 | TCP + TLS, sessions and file transfers | phone (another port if 47821 is taken; the `announce` says which) |

## Discovery

The PC sends `discover` to the broadcast address of every IPv4 interface that is up, every 3 seconds
while it has no live session, from an ephemeral port:

```json
{"t":"discover","v":1,"pcId":"7f3c…","pcName":"DESKTOP-AMR"}
```

The phone answers by unicast to the sender's address and port:

```json
{"t":"announce","v":1,"id":"b41e…","name":"Galaxy S24","model":"SM-S921B","manufacturer":"samsung","port":47821}
```

`id` is a random UUID created on first launch and kept for the life of the install. Two optional
flags appear only when true: `"disconnected": true` while the phone's user has disconnected, and
`"resume": true` for 60 seconds after the phone's user chose Connect (see Disconnecting). The PC also
connects straight to the last address it saw for a paired phone, so a sleeping phone that misses a
broadcast is still found.

## TLS

The phone's certificate is a self-signed EC P-256 certificate whose private key lives in
AndroidKeyStore under the alias `duet-tls`. TLS 1.2 or later. The PC does not check the
certificate chain; it compares the SHA-256 of the certificate's DER encoding (the fingerprint) with
the one pinned at pairing. While pairing there is nothing pinned yet, and the pairing code is what
proves both sides see the same certificate.

## Pairing

The PC opens a session and sends:

```json
{"t":"pair","v":1,"pcId":"7f3c…","pcName":"DESKTOP-AMR","nonce":"<base64 of 16 random bytes>"}
```

Both sides compute the pairing code: `SHA-256(certificate DER || nonce bytes)`, take the first four
bytes as a big-endian unsigned 32-bit integer, reduce it modulo 1 000 000 and print it as six digits
with leading zeros. The PC shows the code; the phone shows the code with Pair and Decline. The phone
waits at most 60 seconds, then answers one of:

```json
{"t":"paired","token":"<base64 of 32 random bytes>"}
{"t":"rejected","reason":"declined"}
```

After `paired` the phone sends `welcome` and the session continues as if it had started with
`hello`. The PC stores the phone id, name, model, fingerprint, token, last address and port. The
phone stores the PC id, name and the SHA-256 of the token.

## Session start

A paired PC opens every session with:

```json
{"t":"hello","v":1,"pcId":"7f3c…","pcName":"DESKTOP-AMR","token":"<base64>","app":"1.0.1","resume":false}
```

`resume` is true when the PC's user just chose Connect. The phone answers `rejected` (`reason`:
`unknown-pc`, `bad-token`, or `disconnected` while disconnected and `resume` is false) and closes,
or:

```json
{"t":"welcome","v":1,"id":"b41e…","name":"Galaxy S24","model":"SM-S921B","manufacturer":"samsung","android":"16","sdk":36,"app":"1.0.0"}
```

followed by a `battery` and an `adb` message. The phone holds one session at a time; a new
authenticated session replaces the old one.

## Heartbeat

The PC sends `{"t":"ping"}` every 5 seconds and the phone answers `{"t":"pong"}`. The PC closes the
session after 15 seconds without receiving anything, and the phone after 30 seconds.

## Phone to PC

| Message | Meaning |
| :--- | :--- |
| `{"t":"battery","level":82,"charging":true}` | Sent at session start and whenever the level or charging state changes |
| `{"t":"adb","wirelessDebugging":true,"canEnable":true,"tlsPort":37411,"pairingPort":null,"developerOptions":true}` | Wireless debugging state. `developerOptions`: Developer options are on, sent only when true. `canEnable`: the app holds `WRITE_SECURE_SETTINGS`. `tlsPort`: the phone's own `_adb-tls-connect._tcp` port, `null` when not found. `pairingPort`: the `_adb-tls-pairing._tcp` port while the system pairing dialog is open, else `null`. Sent at session start and on every change |
| `{"t":"notification","key":"0|com.whatsapp|…","package":"com.whatsapp","app":"WhatsApp","title":"Sam","text":"On my way","time":1795000000000}` | A new or updated notification, when mirroring is on. Ongoing, silent group-summary and Duet's own notifications are not sent |
| `{"t":"notificationRemoved","key":"…"}` | The notification was dismissed on the phone |
| `{"t":"clipboard","text":"…"}` | Put this text on the PC clipboard |
| `{"t":"streamRequest","mode":"audio"}` | The user asked from the phone. `mode`: `audio`, `screen` or `stop` |
| `{"t":"fileOffer","id":"c2…","name":"IMG_2041.jpg","size":2481152,"mime":"image/jpeg"}` | The user shared a file to the PC; the PC fetches it |
| `{"t":"disconnect"}` | The phone's user disconnected; the phone closes the session (see Disconnecting) |

## PC to phone

| Message | Meaning |
| :--- | :--- |
| `{"t":"streamState","mode":"audio"}` | `mode`: `idle`, `connecting`, `audio`, `screen`. Optional `error`: `needs-adb-pairing`, `adb-unavailable`, `engine-failed`. Drives the tile and the streaming notification |
| `{"t":"enableWirelessDebugging"}` | Switch wireless debugging on when `canEnable`; the phone answers with `adb` |
| `{"t":"ring"}` / `{"t":"stopRing"}` | Ring the phone at alarm volume until stopped on either side |
| `{"t":"clipboard","text":"…"}` | Put this text on the phone clipboard |
| `{"t":"unpair"}` | Forget this PC; the phone closes the session |
| `{"t":"disconnect"}` | The PC's user disconnected; the phone closes the session (see Disconnecting) |

## Disconnecting

Either side's user can disconnect. Both sides then keep a persisted disconnected flag: the PC stops
reconnecting, the phone answers `hello` with `rejected` / `disconnected`, and any stream stops.

- The side that disconnects sets its flag, sends `{"t":"disconnect"}` if a session is open, and
  closes it. The other side sets its flag when it receives that message.
- When the phone's user disconnects with no session open, its `announce` carries
  `"disconnected": true`, and the PC sets its flag when it sees it.
- PC Connect clears the PC's flag and sends `hello` with `"resume": true`, which clears the phone's.
- Phone Connect clears the phone's flag; its `announce` carries `"resume": true` for 60 seconds,
  which clears the PC's flag, and the PC connects.

## File transfers

A transfer is its own TLS connection to the session port. The first line authenticates and says
what follows:

```json
{"t":"fileGet","pcId":"7f3c…","token":"<base64>","id":"c2…"}
```

The phone writes exactly `size` raw bytes of the offered file and closes.

```json
{"t":"filePut","pcId":"7f3c…","token":"<base64>","name":"report.pdf","size":120394,"mime":"application/pdf"}
```

The PC writes exactly `size` raw bytes; the phone saves them to `Downloads/Duet` and answers
`{"t":"fileSaved","name":"report.pdf"}` (the name it was saved under) or
`{"t":"rejected","reason":"…"}`.

## Streaming, end to end

1. The PC sends `streamState` `connecting`.
2. If `wirelessDebugging` is false and `canEnable` is true, the PC sends `enableWirelessDebugging`
   and waits up to 5 seconds for an `adb` message with a `tlsPort`.
3. The PC runs `adb connect` against `host:tlsPort`, then `host:5555`, then the matching entry of
   `adb mdns services`.
4. Once connected, if `canEnable` is false, the PC grants it:
   `adb -s <serial> shell pm grant com.projectgraphite.duet android.permission.WRITE_SECURE_SETTINGS`,
   then sends `enableWirelessDebugging` so the phone reports `canEnable: true`.
5. The PC starts scrcpy against that serial and sends `streamState` `audio` or `screen`; it sends
   `idle` when scrcpy exits, and `idle` with `error` when a step fails.

When adb cannot connect and `canEnable` is false, the PC opens its one-time streaming setup instead
of reporting an error. Setup follows the phone's `adb` messages step by step, runs
`adb pair host:pairingPort <code>` with the code the user types, then steps 3 and 4 above, and
starts the stream the user asked for.
