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
  show a six-digit code derived from those numbers and the phone's certificate. You accept only if
  the two codes match, so nobody in between can pair instead.
- After pairing, the PC pins the phone's certificate fingerprint, and the phone gives the PC a
  random 32-byte token, of which it keeps only a SHA-256 hash. Every session, file transfer and
  stream is a TLS connection on which the PC checks the certificate and the phone checks the token.
- The phone answers only peers on private or link-local network addresses, its own Bluetooth
  connections and, while Away mode is on, connections it initiates to the PC, and limits how many
  unidentified connections it holds.
- Away mode (off by default, switched on only at the PC, never by the phone) connects directly,
  through a relay the PC joined, or both. Directly, the PC listens on TCP port 47824 and asks the
  router through UPnP to forward one port to it, so the PC is reachable from the internet on that
  port meanwhile. The phone connects to the PC and sends a 93-byte preface: a time, a random nonce and an
  HMAC-SHA256 under a key derived from the pairing token.
  The PC closes without answering on a bad tag, a time more than 120 seconds off or a nonce it has
  seen in the last five minutes, and limits unfinished and failed connections per source address.
  Only then does the usual certificate-pinned TLS session start, with the phone as the TLS server
  and the PC checking its certificate, and the phone checking the token. Pairing and discovery are
  refused on this route.
- A relay passes bytes between the two devices and is not trusted. The preface, TLS, the pinned
  certificate and the token are the same inside it, so a relay, or someone who takes one over, can
  cut connections and see their time, size and addresses, but cannot read them, change them or act
  as either device. Each device signs the relay's random challenge with a P-256 key made for that
  relay, over the relay's host name and the purpose, so a signature cannot be reused on another
  relay or for another request. The PC's key is sealed with DPAPI and the phone's stays in the
  Android Keystore. A relay has one owner. Others join only with an invite that works once, for one
  day, and is stored as a hash. A device can call only devices of the same person, and the owner
  can remove a person at once. The relay limits attempts per address, and speed and monthly data
  per person. Opening a `duet:` link only fills in the invite; joining takes a click on Join.

A paired PC can ask the phone to show its screen, play its audio or start its camera (the phone asks
you to agree once, and Android asks each time unless hands-free extras are set up). It can also
receive notifications if you allowed access, write to the clipboard, save files to `Downloads/Duet`,
ring the phone, change shared settings, read device information, and tap, type, copy and paste
during a controlled screen session while Duet's accessibility service is active.

When the phone has hands-free extras and "Show screen with" is set to scrcpy over Wi-Fi, a paired PC
on the same Wi-Fi can also ask the phone to enable Developer options, USB debugging and wireless
debugging for a mirror session; the phone restores all three when the session ends, disconnects for
60 seconds, or when Duet next starts. `adb` still accepts only computers you have authorised.

A paired phone can put text on the PC's clipboard, send files into the PC's Downloads\Duet, show
notifications on the PC, ask the PC to start or stop playing its audio or showing its screen, make
the PC ring, lock the PC, change the PC's shared settings (it can turn Away mode off, never on),
and read its device information and status (locked or in use, idle time, processor, memory and
disk). It can press the PC's media and volume keys (play or pause, next, previous, volume up, down
and mute; at most 10 a second), and open a web link in the PC's default browser while the PC is
unlocked (`http` and `https` only, at most 2048 characters, one launch attempt a second; the PC
opens the normalised address and nothing else from the message). The PC refuses a link when Duet
saw a lock, or when the desktop that receives input is not the interactive one, and it refuses
when it cannot tell. On the phone, the "Open on PC" share target shows a confirmation with the
PC's name and the link's host, and only a tap on Open sends the request, so another app on the
phone cannot trigger it silently. Both features work on every route and have no switch. Only when
you have enabled a mod on the PC can the phone view its content and interact with it (see Mods).

Only when you have enabled "Allow this phone to view and control this PC" on the PC (off by
default, tied to the current pairing and never writable from the phone) can the paired phone view
and control the PC's screen, and hear what the PC plays while it does. The phone does not ask for
its screen lock before a session; "Lock Duet" in the phone's Settings, off by default, asks for the
screen lock or biometric whenever Duet is opened again. While the screen is viewed, the PC shows an
always-on-top indicator with a Stop button. By default the PC uses no privileged service, ends the session and releases
all held keys and buttons on Stop, switch-off, disconnect, unpair, lock, sleep or a secure desktop
(such as an administrator prompt), and accepts only bounded input from the active session within
the selected monitor and key allowlist.

### Mods

Duet ships with no mods. You install and enable mods on the PC; the phone cannot do either. A mod
that bundles a program runs with your Windows account's permissions (not sandboxed) and should be
trusted like any installed program. Duet enforces these boundaries between Duet and each mod:

- Before you enable a mod, its page lists whether it runs a program, what it reads from Duet, what
  actions it can take and which secrets it requests. Requests beyond those permissions are refused.
  If a mod's requested permissions change, or any file in a manually installed mod changes, Duet
  disables it until you re-enable it.
- Downloads use HTTPS only and are verified against the size and SHA-256 hash from the mod catalogue
  or GitHub. Files are extracted only into the mod's own folder and rejected if the mod requests
  more permissions than listed. Updates are never installed automatically.
- A mod can send a file to the phone only after you confirm that file on the PC.
- Local HTTP mod requests are restricted to `localhost` or `127.0.0.1`.
- Mod UI supports plain text and icon names only, never HTML. Opening a browser page on the PC is
  allowed only when declared, and only over `https`.
- Secrets requested by a mod are stored in Windows Credential Manager, where any program running under
  the same Windows account can read them.
- The phone can only interact with enabled mods. Each mod defines what its actions do; for example,
  a coding-agent mod can approve an action or send a new instruction. A mod can mark sensitive
  buttons to require unlocking the phone first.

### Lock screen and administrator prompts

A second PC-only switch, "Also at the lock screen and administrator prompts", is off by default and
needs an administrator's approval in Windows to turn on or off. While it is on:

- The `DuetHost` service (DuetService.exe) runs as SYSTEM. During a PC screen session it starts
  DuetDesktopHost.exe as SYSTEM in the console session, which captures whichever desktop has the
  input (normal, lock screen or administrator prompt), injects the phone's input there, and lets
  the phone send Ctrl+Alt+Del. Locking the PC no longer ends the session; sleep still does.
- The service and the helper are reachable only through local named pipes that refuse remote
  clients. They accept a caller only if it is the installed `Duet.exe`, running as the user of the
  active console session at medium integrity or above, checked on every connection from the pipe
  client's token.
- On every desktop except the normal one the helper shows a notice "<phone name> is viewing this
  PC". It sends no picture of such a desktop, and accepts no input there, unless that notice is
  shown, and it ends the session if it cannot keep the notice visible. Ctrl+Alt+Del is accepted
  only after the first picture of a session has been sent, at most once a second.

**What this does not protect against, by design.** Pairing, the phone link and every input rule
live in `Duet.exe`, which runs as the signed-in user, not in the service. So while the switch is
on, another program already running under the same Windows account can drive `Duet.exe` or stand in
for it, and anyone who controls the paired phone and can unlock it can answer an administrator
prompt. Either can therefore gain administrator rights on the PC through Duet. The switch says so
where it is turned on. We treat that as the documented limit of this option, not as a
vulnerability; a way for anyone else to reach the service or the helper (another user, a lower
integrity process, the network, or a phone that is not paired) is a vulnerability and we want to
hear about it.

The optional hands-free extras, granted once over USB with adb, let the phone skip Android's
screen-sharing dialog, start from the background, and switch its own accessibility service on for
a screen session with control and off afterwards. On phones set up with Duet 1.0 or 1.1, a paired
PC can also ask the phone to switch wireless debugging on for up to 60 seconds, once, to grant the
first two extras.

## In scope

- Duet for Windows, Duet for Android and the protocol between them, including the Away mode
  listener and preface.
- The relay in `relay/`: joining without an invite, reaching another person's devices, reading or
  changing what passes through it.
- The `DuetHost` service and its desktop helper.
- What Duet and its mods library enforce: a mod running while disabled, exceeding its declared Duet
  permissions, or installing a file that does not match its catalogue entry.

## Out of scope

- Attacks that need an unlocked phone or a signed-in PC in the attacker's hands, or that start from
  an already compromised device. This includes gaining administrator rights from the same Windows
  account, or from the paired phone, while "Also at the lock screen and administrator prompts" is
  on (see above).
- Seeing that the Away mode port is open on a home address, or flooding it or a relay.
- What a relay's operator can see by design: names, times, addresses and amounts of data.
- The details the devices show before pairing to anyone on the same local network or paired over
  Bluetooth: the PC's computer name, and the phone's name, model and manufacturer.
- Flooding or blocking the local network or Bluetooth.
- What a mod's program does with your Windows account permissions once enabled. Please still report
  any harmful mod so we can remove it from the catalogue.
- Tricking a user into accepting a pairing code they did not verify.
- Vulnerabilities in scrcpy, adb, FFmpeg, SDL, libusb, Android or Windows themselves. Please report
  those to their projects; tell us too if Duet ships an affected version.
