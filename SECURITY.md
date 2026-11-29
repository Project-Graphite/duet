# Security policy

## Supported versions

Security fixes go into the latest release only. Please update to it before reporting.

## Reporting a vulnerability

Report vulnerabilities privately through GitHub's private vulnerability reporting: open the
repository's Security tab and choose "Report a vulnerability", or go to
<https://github.com/Project-Graphite/duet/security/advisories/new>.

Please do not open a public issue for a vulnerability. Include the Duet versions on both devices,
the Windows and Android versions, the steps to reproduce, and what an attacker gains. We aim to
acknowledge the report, keep you informed, and credit you in the release notes if you wish.

## Trust model

- Pairing: the PC and the phone each commit to a random number before seeing the other's, and both
  show a six-digit code derived from those numbers and the phone's certificate. The person accepts
  only if the two codes match, so nobody in between can pair in their place.
- After pairing, the PC pins the phone's certificate fingerprint, and the phone gives the PC a
  random 32-byte token, of which it keeps only a SHA-256 hash. Every session, file transfer and
  stream is a TLS connection on which the PC checks the certificate and the phone checks the token.
- The phone answers only peers on private or link-local network addresses, its own Bluetooth
  connections and, while Away mode is on, its own relay pipes, and limits how many unidentified
  connections it holds.
- Away mode (off by default): when both apps connect through a relay over WebSocket/TLS, the same
  end-to-end encrypted, certificate-pinned TLS session runs inside the relay pipe unchanged, so the
  relay sees only encrypted bytes and cannot read, alter or impersonate either device. Room names
  are derived from the pairing secret (or generated randomly per allowed stream) and identify
  neither device nor user; pairing and discovery are refused over the relay.

A paired PC can ask the phone to show its screen, play its audio or start its camera (the phone
asks its person to agree once, and Android asks each time unless the hands-free extras are set
up), receive its notifications if the person allowed that, put text on its clipboard, save files
into Downloads/Duet, make it ring, change the phone's shared settings, read its device
information, and tap, type, copy and paste on it while Duet's accessibility service is on during a
screen session with control.

A paired phone can put text on the PC's clipboard, send files into the PC's Downloads\Duet, show
notifications on the PC, ask the PC to start or stop playing its audio or showing its screen, make
the PC ring, lock the PC, change the PC's shared settings and read its device information. Only
when the PC's person has switched on the Beacon extension can the phone also read what the Claude
agents on the PC are doing, approve, deny or answer their requests and send them prompts; the PC
passes on only those requests to Beacon and nothing else of Beacon's interface.

Only when the PC's person has switched on "Allow this phone to view and control this PC" (off by
default, tied to the current pairing and never writable from the phone) can the paired phone view
and control the PC's screen. Before every session the phone requires its screen lock or biometric
(phones with no screen lock are refused) and hides the viewer from screenshots and recent-apps
previews, while the PC shows an always-on-top indicator with a Stop button. The PC runs without a
privileged service, ends the session and releases all held keys and buttons on Stop, switch-off,
disconnect, unpair, lock, sleep or a secure desktop (such as an administrator prompt), and accepts
only bounded input from the active session within the selected monitor and key allowlist.

The optional hands-free extras, granted once over USB with adb, let the phone skip Android's
screen-sharing dialog, start from the background, and switch its own accessibility service on for
a screen session with control and off afterwards. On phones set up with Duet 1.0 or 1.1, a paired
PC can also ask the phone to switch wireless debugging on for up to 60 seconds, once, to grant the
first two extras.

## In scope

- Duet for Windows, Duet for Android and the protocol between them.
- The Away mode relay code in `relay\`. A relay that someone else runs is theirs to secure.

## Out of scope

- Attacks that need an unlocked phone or a signed-in PC in the attacker's hands, or that start from
  an already compromised device.
- The details the devices show before pairing to anyone on the same local network or paired over
  Bluetooth: the PC's computer name, and the phone's name, model and manufacturer.
- Flooding or blocking the local network or Bluetooth.
- Persuading the person to accept a pairing code they did not check.
- Vulnerabilities in scrcpy, adb, FFmpeg, SDL, libusb, Android or Windows themselves. Please report
  those to their projects; tell us too if Duet ships an affected version.
