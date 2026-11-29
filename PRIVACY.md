# Duet privacy policy

Last updated: 29 November 2026

This policy covers Duet for Windows and Duet for Android, published by Project Graphite at
<https://github.com/Project-Graphite/duet>.

## In short

Duet connects your Android phone to your Windows PC. By default, everything it does happens directly
between those two devices on your local network or over Bluetooth. Duet has no account, no
analytics, no advertising and no tracking. If you switch on Away mode (off by default), the two apps
pass their encrypted connection through a relay server over the internet; the relay sees only
encrypted bytes and stores nothing. Project Graphite cannot read anything that passes through Duet
and never receives anything Duet stores.

## How the two devices talk

Duet for Windows (the PC) finds Duet for Android (the phone) on your local network or over
Bluetooth and connects to it directly. Unless you switch on Away mode (see below), nothing goes
through the internet or through a server.

The first time, you pair the two by checking that both screens show the same six-digit code. From
then on every connection is encrypted with TLS, and the PC accepts only the phone whose certificate
it remembered at pairing. The phone accepts only PCs it was paired with, which prove themselves with
a secret token from pairing. Over Bluetooth, the operating systems' own Bluetooth encryption sits
underneath as well.

To find each other before a connection, the devices exchange a few details that are not encrypted:

- The PC sends its computer name and a random Duet id to every device on the local network that
  listens for Duet, and to phones paired with Windows over Bluetooth.
- The phone answers any device on the local network that asks with its device name, model,
  manufacturer and a random Duet id. It only answers addresses on private or link-local networks.

## Away mode

Away mode is off by default. It needs the address of a relay server, which you enter in Duet for
Windows; until you do, Away mode cannot be switched on. Duet does not come with a relay address and
Project Graphite does not run one. Once an address is set, Away mode can be switched on or off from
either app. While it is on and the phone and PC cannot reach each other on the local network or
over Bluetooth, each app connects out to that relay over the internet (a WebSocket over TLS), and
the relay passes the connection between them.

The existing end-to-end encrypted, certificate-pinned connection between the two apps runs through
the relay unchanged. The relay sees only encrypted bytes, cannot read or change them, and cannot
pretend to be either device. What the relay can see is the IP addresses of both devices, the time
and size of the traffic, and a random-looking room name derived from the pairing secret (plus a
random room name for a PC screen stream) that identifies neither device nor user. The relay in this
repository stores nothing and keeps no logs of room names or content.

Only these features work over the relay: clipboard text, notifications, text messages, calls (the
call's sound stays on the phone), now playing, Do Not Disturb, ring, lock PC, phone status and
information, Claude agents through Beacon, and PC screen at lower quality. Audio, the phone's
screen, camera, files, photos, pictures in messages and in the clipboard, phone storage, updates
and hands-free setup need the same local network. Pairing is never possible through the relay.

The relay's source code is in the repository under `relay\`, written to run on Cloudflare Workers.
Whoever runs the relay you use, and the service it runs on, can see what is listed above; a relay
on Cloudflare is processed by Cloudflare under its own privacy policy. Use a relay you run yourself
or one run by someone you trust. To stop using the relay, turn Away mode off in Duet's settings or
clear the relay address.

## What travels between the PC and the phone

Only what a feature needs, and only while you use it:

- Connection: the phone's name, model, manufacturer, Android version and Duet version; the PC's
  computer name and Duet version; and the random ids both apps create at install.
- Battery: the phone's battery level and whether it is charging.
- Device information, at connection and every minute. From the phone: Android version, security
  update date, manufacturer and model, battery level, charging, temperature and health, free and
  total storage and memory, display size and refresh rate, network type, its local IPv4 address and
  Wi-Fi link speed, time since start-up and Duet version. From the PC: computer name, Windows
  version, battery level and charging (if it has a battery), time since start-up and Duet version.
- Shared settings: the values of the settings both apps show, such as clipboard sync or which
  camera to use.
- Screen: a video of the phone's whole screen, while you show it on the PC. If you use the phone
  from the PC, the PC sends your taps, scrolls, keys and typed text to the phone.
- PC screen: a video of the PC monitor you chose, while you view it on the phone, and the taps,
  clicks, drags, scrolls, keys and typed text the phone sends back. This is off by default and can
  only be switched on at the PC ("Allow this phone to view and control this PC"); the phone cannot
  switch it on. Before every session the phone asks for its screen lock or fingerprint (a phone
  without a screen lock cannot use it). While it is viewed, the PC shows an always-visible
  indicator with a Stop button. Sharing stops when either side stops it, when the PC switch is
  turned off, when the connection drops, when the pairing is removed, and when the PC locks, sleeps
  or shows an administrator prompt; it does not work while the PC is locked or shows an
  administrator prompt. The picture is sent only to the paired phone over the same encrypted
  connection (at lower quality through the relay when away), is not recorded or stored by Duet, and
  is hidden from the phone's screenshots and recent-apps previews.
- Audio: the sound that apps on the phone play as media, games or unknown use, while you play it
  on the PC. Duet does not use the phone's microphone. Audio over Bluetooth is ordinary Bluetooth
  audio from the phone to the PC.
- Camera: video from the phone's back or front camera, while an app on the PC uses the Duet
  camera. No sound.
- Notifications: for each new notification on the phone, the app's name and package name, the
  title, the text and the time, while notification access is allowed on the phone and "Show the
  phone's notifications on the PC" is on. Notifications that are ongoing, that have no title and no
  text, that only group others, and Duet's own are not sent. With each one come the titles of its
  actions (such as Reply or Mark as read) and the app's icon once per app. From the PC: the action
  you pick, the text of a reply you type, a dismissal, and your per-app choice (Off, Feed or Banner);
  the phone sends nothing for apps set to Off.
- Do Not Disturb and status: the phone's Do Not Disturb mode (which either side can change), its
  battery level and charging, Wi-Fi and mobile signal strength, network type and whether Bluetooth is
  on.
- Media: what plays on the phone (app, title, artist, album, length, position, playing or paused, and
  the cover art), and the play, pause, skip and seek commands you give on the PC.
- Photos: when you open Photos on the PC, the list of photos and screenshots on the phone (id, date,
  size, type), the thumbnails it shows, the full pictures you open, copy, save or drag out, and your
  delete requests (Android asks on the phone before deleting). A new screenshot is announced to the
  PC.
- Messages: when you open Messages on the PC, your SMS conversations (number, contact name, last
  message, date, unread count), the messages of the conversation you open with their MMS pictures,
  new messages as they arrive, and the SMS you send from the PC.
- Calls: your call history (number, contact name, type, date, length), contact names and numbers that
  match what you search for, the number you dial, and the state of a call with the caller's number
  and name, with your Answer, Decline and End. The call's sound stays on the phone.
- Phone storage: when you browse the phone's files from the PC, folder listings (names, sizes,
  dates), the files you open, copy or upload, and your rename, new-folder and delete requests
  (deleted items go to a ".Duet recycle" folder on the phone).
- Clipboard: "Clipboard sync" chooses what goes across by itself: Off, PC to phone, Phone to PC or
  Both ways (the default). PC to phone, text you copy on the PC goes to the phone at once; the PC
  skips text that apps mark to stay out of clipboard history, cloud clipboard or clipboard
  monitoring, as password managers do. Phone to PC, automatic copying is off while "Safe for
  banking apps" is on (the default); when it is off, text goes to the PC when you copy while Duet
  control or the hands-free extras are on, otherwise when you open Duet. Clips Android marks as
  sensitive are never sent. In every mode, what you send on purpose ("Copy to PC" in the text
  selection menu of other apps, Send clipboard, sharing text to Duet, Ctrl+V or copy in the mirror
  window) goes across. Copied pictures follow the same rules as text, scaled down to fit 1 MB, and
  need the same local network.
- Files: the files you choose to send, with their names, sizes and types.
- Find my device: requests to ring the phone or the PC and to lock the PC, and whether each is
  ringing.
- Claude agents (only with the Beacon extension on; see below).
- State: whether the phone screen, PC screen, audio, camera and ringing are running (and the PC's
  list of monitors while PC screen is allowed), the phone's Bluetooth state, and which of the
  optional one-time grants the phone holds.

## The Beacon extension

Beacon is a separate app that runs Claude agents on the PC. Duet's Beacon extension is off by
default and can only be switched on at the PC. While it is on and the phone asks for updates (its
Claude agents page is open, or you asked to be notified), the PC sends the phone what Beacon shows
about its agent sessions: titles, projects, states, activities, the last message of each session,
and pending requests with the tool name, a preview of what the agent wants to do, the working
folder, questions and their options, and plans. The phone can send back decisions, answers and
prompts, which the PC passes to Beacon. Duet reads Beacon's local access token on the PC to do this,
and never sends or logs it. None of this leaves your two devices through Duet unless Away mode is
on, in which case it travels through the relay encrypted like the rest of the session; what the
agents themselves send to Anthropic is between you, Beacon and Claude.

## What each device stores

On the PC, in %LOCALAPPDATA%\Duet, for your Windows account only:

- settings.json: your Duet settings, and the ids of phones on which the optional extras were set up.
- trust.json: the paired phone's id, name, model, manufacturer, certificate fingerprint, its last
  network address and Bluetooth address, whether it is allowed to view and control this PC, and the
  pairing token, encrypted for your Windows account with Windows Data Protection (DPAPI).
- logs\duet.log: a technical log, kept to about 1 MB plus one older file (duet.log.old). It records
  operations and their outcome: when connections, streams and transfers start and end and why, the
  network address and port used, error types and codes, the phone's name, and the adb commands
  Duet runs with their output, with device serial numbers masked to their last four characters.
  USB mirroring output can include the phone's model. The log does not contain notification text,
  clipboard text, file names, message text, phone numbers, contacts, photos, Beacon content or
  tokens, or the screen, audio or camera content.
- updates: the latest downloaded update, deleted once it is no longer newer.
- cache: app icons, photo thumbnails, the photos and phone files you opened, and MMS pictures, kept
  so they do not travel twice; the oldest are deleted once it passes 256 MB. Deleting the folder is
  safe.
- Downloads\Duet: files you receive from the phone.

Windows shows phone notifications as Windows notifications, and Windows may keep them in its own
notification centre according to your Windows settings. Duet keeps the last 100 notifications,
and the conversations, call history, photo list and folder listings it shows, in memory only, and
forgets them when it quits.

On the phone, in Duet's private app storage:

- Duet's settings, whether you agreed on the "Before you share" page, and a random id for this
  install.
- For each paired PC: its id, its name and a SHA-256 hash of the pairing token (not the token).
- The phone's TLS key, held in the Android Keystore.
- Files you receive from the PC are saved to Downloads/Duet.

Duet for Android opts out of Android's cloud backup and device-to-device transfer, so its settings
and pairings do not leave the phone that way. It writes short technical messages to the phone's
system log (tag "Duet") about sessions, streams and pairing, with the PC's random id and why they
ended; these contain no notification, clipboard, screen, audio, camera or agent content.

## Permissions and access on the phone

Duet for Android asks only for what its features use:

- Nearby devices (and, from Android 17, local network access): to be found by the PC on Wi-Fi and
  to take connections over Bluetooth.
- Notifications: to show that Duet is connected, pairing requests, requests from the PC and
  received files.
- Unrestricted battery use: so the PC can still reach the phone while the screen is off.
- Camera: to use the phone as a camera for the PC. Asked the first time the PC needs it.
- Record audio: Android requires it to capture what other apps play. Asked the first time the PC
  plays the phone's audio. Duet does not record the microphone.
- Screen sharing: Android asks each time the screen or audio starts, unless the optional grant
  below was given.
- Notification access (optional): to send notifications to the PC, run their actions and replies,
  and show what is playing with its controls.
- Photos and videos (optional): to list photos and screenshots for the PC. With "Allow limited
  access" the PC sees only the photos you chose.
- SMS (optional; Android may need "Allow restricted settings" for Duet first): to read, receive and
  send text messages from the PC. Duet sends no MMS and cannot send RCS chats.
- Phone, call log and contacts (optional): to place calls the PC asks for, answer and end them, show
  the call history and search contacts.
- Do Not Disturb access (optional): to change Do Not Disturb from the PC.
- All files access (optional, Android 11 and later): to browse the phone's shared storage from the
  PC. Android/data and Android/obb stay out of reach.
- Storage (Android 9 and older only): to save received files to Downloads/Duet.
- Display over other apps (optional): so the PC can start the screen, audio or camera without a
  tap on the phone.
- Biometric authentication: declared so Android can ask for your screen lock or fingerprint before
  every PC screen session. Android handles the check; Duet never sees fingerprint or other
  biometric data.
- Foreground services for the connection, the camera and screen sharing, starting after the phone
  restarts, keeping Wi-Fi and the phone awake while Duet works, network state and Wi-Fi multicast:
  granted at install, used to keep the connection alive.

The accessibility service, called Duet control, is optional. It lets you use the phone from the PC
while the PC shows the phone's screen: it can tap, swipe and scroll, press Back, Home, Recent apps
and the notifications, lock and wake the screen, and type, copy, cut and paste in the field you
tapped. To do that it can see what is on the screen and the field that has focus. It acts only on
input the paired PC sends during a screen session with control. It stores nothing, and sends nothing
else of what it sees.

By default, "Safe for banking apps" is on in Duet's phone settings. While it is on, Duet keeps Duet
control off unless the PC is controlling the phone at that moment, because some banking apps (such
as InstaPay) refuse to open while any accessibility service is on. In that mode, controlling the
phone from the PC needs the hands-free extras below, and copying from the phone to the PC is manual
("Copy to PC" in the text selection menu, or "Send clipboard"). The setting also offers to turn off
USB debugging. If you turn "Safe for banking apps" off, Duet control also watches for copies while
phone-to-PC clipboard sync is on: it looks at the label of a button you tap for the words Copy or
Cut, and at the fact that an app showed a short pop-up message (not at what the message says), and
then reads the clipboard once to send it to the PC if it changed. It keeps none of this. If you turn
Duet control on yourself in Android's accessibility settings, it stays on until you turn it off
there, and with the hands-free extras Duet turns it on when needed and off when done.

The optional hands-free extras are three permissions Android does not offer to normal apps. Duet
for Windows grants them once, with your consent, over a USB cable with USB debugging on, using
these adb commands:

- appops set com.projectgraphite.duet PROJECT_MEDIA allow: the screen and audio start without
  Android's sharing dialog.
- appops set com.projectgraphite.duet SYSTEM_ALERT_WINDOW allow: Duet may start from the
  background, as with Display over other apps.
- pm grant com.projectgraphite.duet android.permission.WRITE_SECURE_SETTINGS: lets an app change
  secure system settings. Duet uses it only to turn its own accessibility service on and off, to
  turn off USB debugging when you ask it to under "Safe for banking apps", and, once, to turn
  wireless debugging on and off for phones set up with Duet 1.0 or 1.1.
- appops set com.projectgraphite.duet REQUEST_INSTALL_PACKAGES allow (optional): Duet may install
  its own updates from the PC without a trip to "Install unknown apps".
- cmd notification allow_dnd com.projectgraphite.duet (optional): Do Not Disturb access without a
  trip to Android's settings.
- appops set com.projectgraphite.duet MANAGE_EXTERNAL_STORAGE allow (optional): All files access
  without a trip to Android's settings.

## What the PC app accesses

Duet for Windows watches your clipboard while clipboard sync includes PC to phone, reads it when you
send it, and puts text on it when the phone sends some. It reads only the files you drop on its
window or choose to send, and saves received files to Downloads\Duet. It uses the local network,
Bluetooth and paired Bluetooth devices (and the configured relay over the internet while Away mode
is on), plays audio (including an alarm sound when the phone rings the PC), opens its own window
for the phone's screen, offers the Duet camera to apps on Windows 11, locks the PC when the phone
asks, reads basic facts about the PC (name, Windows version, battery, uptime), watches whether the
PC locks or sleeps, and can add a shortcut to your Startup folder. While "Allow this phone to view
and control this PC" is on and the phone starts a PC screen session, it captures the chosen monitor
and sends the phone's mouse, scroll and keyboard input to your Windows session. With the Beacon
extension on, it connects to Beacon's local control pipe on this PC. For USB mirroring and the
hands-free extras it runs its own copy of adb, which lists the Android devices connected by USB.

## Connections to anything else

By default, Duet connects to nothing but the paired device:

- The two apps talk directly to each other over the local network or Bluetooth. Only when Away mode
  is on and no local connection is available do both apps connect to the configured relay server
  over the internet (see Away mode).
- With the Beacon extension on, Duet for Windows also talks to Beacon on the same PC, never over
  the network.
- Duet's copy of adb runs a local server on this PC (port 5038) and talks to the phone over USB,
  or once over the local network for phones set up with Duet 1.0 or 1.1.
- The buttons that open the releases page, or a legal document missing from the install, open
  <https://github.com/Project-Graphite/duet> in your web browser, and the setup shows the releases
  address as a QR code to scan with the phone. Those connections are your browser's, under GitHub's
  privacy policy, not Duet's.

Apart from updates (below) and Away mode when you switch it on, neither app sends anything over the
internet.

## Updates

While "Check for updates automatically" is on (it is on by default), Duet for Windows asks GitHub
for the latest Duet release a minute after it starts and every 12 hours; "Check now" asks at once.
It downloads a newer release from GitHub and checks each file against the checksum GitHub
publishes. Each request is an ordinary HTTPS request whose User-Agent carries Duet's version;
nothing else is sent, and GitHub sees your IP address as with any download. Turning the setting off
stops the automatic checks. The phone never contacts the internet for updates: it gets them only
from the paired PC, over the encrypted link.

## Removing everything

- Unpair: forget the phone in Duet's settings on the PC, or forget the PC on the phone.
- Uninstall Duet for Windows in Windows Settings, then delete %LOCALAPPDATA%\Duet and, if you wish,
  Downloads\Duet.
- Uninstall Duet for Android like any app. That removes its settings, pairings, key and grants.
  Received files stay in Downloads/Duet until you delete them.
- If you turned on USB debugging or wireless debugging for Duet, you can turn them off in
  Developer options.

## Other people's information and children

Notifications, the screen, audio, the camera and files can contain other people's information,
such as their messages, names and faces. Duet only moves that information between your own two
devices, but you are responsible for how you use and share it, and for following the laws that
apply where you live.

Duet is not directed at children, and Project Graphite does not collect information from anyone.

## Changes to this policy

Changes are published in this file in the repository and noted in the release notes of the
version that brings them. The date at the top shows the last change.

## Contact

Questions about this policy: open an issue at <https://github.com/Project-Graphite/duet/issues>.
To report a security problem privately, follow SECURITY.md.
