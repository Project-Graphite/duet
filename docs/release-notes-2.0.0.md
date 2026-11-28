Duet 2.0 brings Phone Link's features to Duet, on a new design of its own.

## What's new

- **Messages:** your SMS conversations on the PC, with replies, new texts and MMS pictures.
- **Calls:** a dialer, contacts and call history; answer and decline an incoming call from the PC.
  The call's sound stays on the phone.
- **Photos:** your recent photos and screenshots. Open, save, copy, drag out, delete, or edit in
  Snipping Tool.
- **Notifications you can act on:** reply, use their buttons, and dismiss on either device. Choose
  per app whether it shows.
- **Now playing:** see and control what the phone plays, with album art and seek.
- **Do Not Disturb and phone status:** set Do Not Disturb from the PC; see battery, signal, Wi-Fi
  and Bluetooth.
- **The phone's storage:** browse, open, copy, upload, rename and delete files on the phone.
- **Pictures on the clipboard** both ways, and drop files on the phone's screen window to send them.
- **A new design on both apps:** Duet's own look in light and dark, a dashboard of live widgets you
  arrange, and every feature in its own view.
- **No pop-ups unless you want them:** nothing floats on either device by default; turn each kind
  on in Settings, Pop-ups.
- **The notification button on the phone** plays audio by default; choose another in Settings.

## Good to know

- Messages, calls, photos and storage ask for their permission on the phone the first time you use
  them. For messages and call history, Android may ask you once to allow restricted settings for
  Duet in its app info page.
- Duet never runs a program file from the phone on the PC; it opens its folder instead, and files
  from the phone are marked as downloaded.
- Emergency numbers and service codes can only be dialled on the phone.
- Not possible for any app outside Microsoft and the phone makers: call sound on the PC, sending
  RCS (reply through notifications instead), phone apps in their own windows, and unlocking the PC.

## Upgrading

On 1.4.0 or later, open About in Duet for Windows and choose **Install and restart**; the phone then
offers its update. On anything older, install `Duet-Setup-2.0.0.exe` and `Duet-2.0.0.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.0.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
