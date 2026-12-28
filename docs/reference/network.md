# Network and protocol

Duet uses a small set of fixed ports and a line-based JSON protocol, with limits that both apps enforce.

## Ports

| Port | Protocol | Side | Purpose |
| :--- | :--- | :--- | :--- |
| 47820 | UDP | Phone (listens), PC (broadcasts) | Discovery: `discover` and `announce` messages |
| 47821 | TCP | Phone | Session connection. A phone may announce a different port |
| 47824 | TCP | PC | Away mode listener. Setup adds the Windows Firewall rule `Duet Away` |
| 443 | TCP | Relay | WebSocket at `/duet`, opened by both devices when the PC joined a relay |
| 5038 | TCP, loopback | PC | Local adb server of Duet's own copy of adb |

While Away mode connects directly, the PC also asks the router, through UPnP, to forward one external port to port 47824. A relay needs no open port on either device's network.

## Protocol constants

| Name | Value | Meaning |
| :--- | :--- | :--- |
| `PROTOCOL_VERSION` | `1` | Version in `discover`, `announce` and pairing messages |
| Maximum line | 1 MiB | Maximum length of one JSON message line on the session |
| Maximum stream packet | 4 MiB | Larger packets are rejected |
| Video frame rate | 1 to 120 | Accepted range |
| Video bitrate | 100000 to 50000000 bits per second | Accepted range |
| Away video limits | 1280 pixels, 30 frames a second, 3 Mbit/s | Applied on the Away route |
| Mobile data limits | 960 pixels, 20 frames a second, 1 Mbit/s | Applied on the Away route while **Save mobile data** is in effect |
| Session hold | 30 seconds on the PC, 40 seconds on the phone | How long a dropped session waits for another route |
| Buffered messages | 4 MiB on each side | Messages buffered until the other side confirms them |
| Away preface | 93 bytes | Time, nonce and HMAC-SHA256. Rejected beyond 120 seconds of clock difference or on a nonce seen in the last five minutes |
| Maximum download | 4 GiB | Largest file the PC accepts |
| Transfer header | 64 KiB | Largest transfer header line |
| PC media keys | 10 a second | Rate limit on media and volume keys |
| Open on PC | 2048 characters, one attempt a second | `http` and `https` links only |

## Message format

Each message on the session is one JSON object on one line. The `t` field names the message type, for example `announce`, `pairNonce`, `awayEndpoints` or `relayKey`. Duet for Android ignores unknown fields and drops a message that has no `t`.

## Stream bitrate

The PC derives a bitrate from the picture size, frame rate and quality.

| Size | Base bitrate (60 frames a second) |
| :--- | :--- |
| 1280 | 4 Mbit/s |
| 1920 | 8 Mbit/s |
| 2560 | 14 Mbit/s |
| native | 20 Mbit/s |

The base is scaled by `fps / 60` (not below 0.5), by the quality scale (Saver 0.5, Balanced 1, High 2) and by the number of displays, then clamped to 1 to 50 Mbit/s.
