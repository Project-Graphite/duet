Duet 2.6.0 makes Away mode a direct connection to your PC, brings the PC's sound and lock screen to
PC screen on the phone, and adds previews of the phone's files on the PC.

## What's new

- **Away mode without a relay:** the phone now connects straight to your PC over the internet. No
  relay to run and no outside service. Switch it on in Duet for Windows under Settings, Away, with
  "Connect over" on Auto. Duet opens one port on your router through UPnP; if the router does not
  allow that, forward TCP port 47824 to the PC yourself. Almost everything now works away,
  including audio, the phone's screen, the camera, files and photos.
- **PC sound on the phone:** while you view the PC's screen, the phone plays what the PC plays. The
  Sound switch is in the viewer's menu.
- **A PC screen viewer like Chrome Remote Desktop:** Trackpad and Touch modes, two-finger scroll,
  pinch to zoom, a key strip, one session menu, and a session that resumes by itself after a short
  drop.
- **Lock screen and administrator prompts:** a new switch under PC screen on the PC, "Also at the
  lock screen and administrator prompts", keeps the session going when the PC locks, lets you sign
  in and answer administrator prompts from the phone, and adds Ctrl+Alt+Del. Off by default; it
  asks for administrator approval once. Read the warning below first.
- **Previews on the PC:** pictures, video, audio, text and PDF from the phone open in a pane inside
  Files and Photos. Photos lists videos too.
- **Scrcpy over Wi-Fi is back:** choose it under "Show screen with" on the Screen page to show and
  control the phone without Duet's accessibility service. It needs Hands-free extras. Duet switches
  Developer options, USB debugging and wireless debugging on for the mirror and puts them back
  afterwards.
- **PC status on the phone's Home:** locked or in use, time idle, processor, memory and free disk
  space.

## What changes for you

- **Away mode is switched off by this update and the relay address is dropped.** Turn it on again
  on the PC if you want it. It needs an internet connection with a public address that stays the
  same while you are away, and it opens one port on your router while it is on.
- **Private clipboard clips are now sent.** "Not sent: marked private" is gone: a clip an app marks
  private, such as a password from a password manager, follows the same Clipboard sync rules as any
  other clip, and stays out of clipboard history on the receiving side. With PC to phone sync on,
  passwords you copy on the PC reach the phone. Choose another Clipboard sync mode if you do not
  want that.
- **The lock screen switch is powerful.** While it is on, another program running under your
  Windows account, or anyone who controls your paired phone, could use Duet to get administrator
  rights on the PC. Turn it on only on a PC you trust.
- **Setup adds two things that stay inactive until you use them:** a Windows Firewall rule for
  Away mode, and a Windows service for the lock screen switch, installed disabled.

## Upgrading

Open About in Duet for Windows and choose **Install and restart**; the phone then offers its
update. Update both: 2.6.0 apps expect each other. On anything older than 1.4.0, install
`Duet-Setup-2.6.0.exe` and `Duet-2.6.0.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.6.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
