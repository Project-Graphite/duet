Duet 2.5.0 adds the PC's screen on the phone, a way to stay linked away from home, and a mode that
keeps Duet out of the way of banking apps.

## What's new

- **PC screen on the phone:** see and control the PC from the phone with touch and a keyboard. Off
  until you allow it on the PC under PC screen. The phone asks for its screen lock or fingerprint
  each time, and the PC shows who is viewing with a Stop button. It works only while the PC is
  unlocked.
- **Away mode:** stay linked over the internet when the phone and PC are on different networks.
  Duet comes with no server: you run the small relay in the
  [`relay`](https://github.com/Project-Graphite/duet/tree/main/relay) folder yourself (it fits
  Cloudflare's free plan), enter its address in Duet for Windows under Settings, Away, and switch
  Away mode on. The link stays end-to-end encrypted, so the relay cannot read it. Clipboard text,
  notifications, messages, calls, now playing, Do Not Disturb, ring, lock PC, phone status, Claude
  agents and PC screen at lower quality work away; streaming and files need the same network.
- **Safe for banking apps:** on by default on the phone. Duet's accessibility service stays off
  unless the PC is controlling the phone, so apps such as InstaPay that refuse to open while an
  accessibility service is on are not blocked by Duet. No banking app's behaviour can be promised.
- **Copy to PC:** select text in most apps on the phone and choose Copy to PC.
- **Cleaner screens on both apps:** a simpler Overview and Settings on Windows, and a calmer Home
  and Settings on the phone.

## What changes for you

- **Phone to PC clipboard is manual by default.** With Safe for banking apps on, use Copy to PC or
  Send clipboard. To copy from phone to PC automatically again, turn Safe for banking apps off on
  the phone under Settings, Banking apps; banking apps may then refuse to open.
- **Controlling the phone from the PC** needs Hands-free extras while Safe for banking apps is on.

## Upgrading

Open About in Duet for Windows and choose **Install and restart**; the phone then offers its
update. Update both: 2.5.0 apps expect each other. On anything older than 1.4.0, install
`Duet-Setup-2.5.0.exe` and `Duet-2.5.0.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.5.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
