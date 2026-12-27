# Duet privacy policy

Last updated: 27 December 2026

This policy covers Duet for Windows and Duet for Android, published by Project Graphite at
<https://github.com/Project-Graphite/duet>.

## In short

Duet connects your Android phone to your Windows PC. Everything it does happens directly between
those two devices: on your local network or over Bluetooth by default, and over the internet if you
switch on Away mode (off by default). Away mode connects them directly, or through a relay if you
join one: a small server run by you or by someone who invited you, which cannot read what passes
through it. Duet has no account, no analytics, no advertising and no tracking, and it uses no relay
unless you join one. Project Graphite cannot read anything that passes through Duet and never
receives anything Duet stores on your devices.

## How the two devices talk

Duet for Windows (the PC) finds Duet for Android (the phone) on your local network or over
Bluetooth and connects to it directly. Unless you switch on Away mode (see below), nothing goes
through the internet.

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

Away mode is off by default and can be switched on only in Duet for Windows; the phone can switch
it off but never on. It works only while "Connect over" is set to Auto. The phone connects straight
to your PC over the internet, through a relay you joined, or whichever of the two answers first.

### Directly

Without a relay, Away mode always works this way. With one, it does so only while "Connect directly
too" is on. Duet for Windows then:

- listens on TCP port 47824 on the PC, through the Windows Firewall rule "Duet Away" that setup
  adds for Duet;
- asks your router, through UPnP on your local network, to forward one external port to that port,
  and reads the router's public address from it. It contacts no "what is my address" service. Duet
  remembers the forward it made in away-mapping.json and removes it when Away mode is switched off,
  when Duet exits and the next time Duet starts. If Duet is closed unexpectedly, the forward can
  stay on the router until Duet next runs;
- tells the paired phone, over the encrypted connection, the addresses at which the PC can be
  reached: the custom address if you entered one, the router's public address and port, and the
  PC's own public IPv6 addresses. The phone saves that list for that PC.

"Connect directly too" is off when joining a relay switched Away mode on for you, and stays on if
Away mode was already on.

When the phone and PC cannot reach each other on the local network or over Bluetooth, the phone
connects to those addresses. If you entered a host name as the custom address, the phone looks it
up through its normal DNS. Each connection starts with 93 bytes that prove the phone holds the
pairing secret, with the time and a random number so a copy cannot be replayed; the PC closes any
connection that fails this without answering. After that, the same end-to-end encrypted,
certificate-pinned connection runs as on the local network.

What others can see: your mobile or Wi-Fi provider and your home internet provider see that the
phone and your home address exchange encrypted traffic, with its time and size, as with any
internet connection. Anyone on the internet who scans your home address can see that a port is
open, but gets no answer from Duet. The PC writes one log line a minute at most about connections
whose proof was right but whose clock was wrong; other refused connections are not logged.

### Through a relay

Duet uses a relay only after you open an invite link on the PC and choose Join. The PC then keeps a
connection to the relay open while Away mode is on, and tells the paired phone the relay's address
over the encrypted connection. The phone connects to the relay when it cannot reach the PC on the
local network or over Bluetooth. The same end-to-end encrypted, certificate-pinned connection runs
through the relay, so whoever runs it cannot read or change what the two devices send each other.

What the relay stores: the name the person who invited you gave you, your PC's computer name and
your phone's name, a public key made for each of them for this relay only, when each was last
connected, and how much data you used each month. Its owner sees your name, whether you are online,
when you were last online and how much data you used this month. Like any server, the relay also
sees your devices' internet addresses and when and how much they send; it uses the addresses in
memory to limit attempts and does not store them. Whoever runs it is responsible for the server it
runs on, and what that server or its web proxy logs is up to them.

"Leave" in Duet's settings deletes your name, devices and usage from the relay, if the relay can be
reached at that moment. The relay's owner can remove you at any time, which deletes the same. When
the owner leaves, only their devices are deleted, so their own access can be set up again.

### In both cases

Everything works over Away mode except pairing, discovery, Hands-free setup, scrcpy over USB, scrcpy
over Wi-Fi and handing the phone its update, which need the same local network. Video is limited to
1280 pixels, 30 frames a second and 3 Mbit/s, and PC sound is compressed. To stop, turn Away mode
off in Duet for Windows or on the phone.

With "Save mobile data" on (the default), the phone tells the PC when it is on mobile data or
another metered network, and both apps then send less. On Android 10 or later, the phone's settings
show how much mobile data Duet used this month. Android counts that; the number stays on the phone.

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
- PC status, at connection, when the PC locks or unlocks and otherwise at most every 10 seconds
  while something changed: whether the PC is locked, the time since its last mouse or keyboard
  input, processor use, memory used and total, free and total space on the Windows drive, battery
  (if it has one) and whether it is on Ethernet, Wi-Fi or no network. The phone shows it on its
  Home and does not store it.
- Shared settings: the values of the settings both apps show, such as clipboard sync or which
  camera to use, and which features you kept under "Only selected features". A feature you
  switched off there sends nothing and accepts nothing.
- Screen: a video of the phone's whole screen, while you show it on the PC. If you use the phone
  from the PC, the PC sends your taps, scrolls, keys and typed text to the phone. With "Show screen
  with" set to scrcpy over Wi-Fi, the picture, sound and input travel through Android's wireless
  debugging on your local network instead (see the hands-free extras below).
- PC screen: a video of the PC monitors you chose, while you view them on the phone, and the taps,
  clicks, drags, scrolls, keys and typed text the phone sends back. This is off by default and can
  only be switched on at the PC ("Allow this phone to view and control this PC"); the phone cannot
  switch it on. While it is viewed, the PC shows an always-visible
  indicator with a Stop button. Sharing stops when either side stops it, when the PC switch is
  turned off, when the pairing is removed, and when the PC locks, sleeps or shows an administrator
  prompt; it does not work while the PC is locked or shows an administrator prompt. If the
  connection drops, the phone tries to resume for up to 30 seconds while the viewer stays open. The
  picture is sent only to the paired phone over the same encrypted connection (at lower quality
  when away) and is not recorded or stored by Duet. In Trackpad mode the PC also sends the shape of its mouse pointer.
- Small pictures of the PC's displays: only while PC screen is allowed and the second PC-only switch
  "Show small pictures of the displays on the phone" is on (off by default; the phone cannot switch it
  on). While Home is open on the phone, the PC sends a picture of each display, at most 640 pixels
  wide or high, every 4 seconds on Wi-Fi and once a minute on any other connection. **The PC shows no
  indicator for these pictures.** None is taken while the PC is locked, asleep or shows an administrator
  prompt. The phone keeps them in memory only, and drops them when it disconnects or the switch is
  turned off.
- PC sound: while a PC screen session is running and Sound is on in the phone's viewer (it is on
  by default), everything the PC plays through its default output is sent to the phone and played
  there. The PC's speakers are not muted. It has no permission of its own: it is allowed exactly
  when PC screen is allowed, runs only during a session, and stops with it. Duet does not use the
  PC's microphone and does not record or store the sound.
- Lock screen and administrator prompts: only while the second PC-only switch "Also at the lock
  screen and administrator prompts" is on (off by default; turning it on or off needs an
  administrator's approval in Windows). The PC screen session then continues when the PC locks and
  shows Windows' lock screen, sign-in screen and administrator prompts, the phone can type on them
  (including your Windows password or PIN, which travel over the encrypted connection like any
  other typed text and are not stored or logged), and the phone can send Ctrl+Alt+Del. On those
  screens the PC shows a notice that the phone is viewing, and sends no picture and accepts no
  input when it cannot show that notice. See "What the PC app accesses" for the service this uses.
- Audio: the sound that apps on the phone play as media, games or unknown use, while you play it
  on the PC. Duet does not use the phone's microphone. Audio over Bluetooth is ordinary Bluetooth
  audio from the phone to the PC.
- Camera: video from the phone's back or front camera, while an app on the PC uses the Duet
  camera. No sound.
- Notifications: for each new notification on the phone, the app's name and package name, the
  title, the text and the time, while notification access is allowed on the phone and "Show phone
  notifications on PC" is on. Notifications that are ongoing, that have no title and no
  text, that only group others, and Duet's own are not sent. With each one come the titles of its
  actions (such as Reply or Mark as read) and the app's icon once per app. From the PC: the action
  you pick, the text of a reply you type, a dismissal, and your per-app choice (Off, Feed or Banner);
  the phone sends nothing for apps set to Off.
- Do Not Disturb and status: the phone's Do Not Disturb mode (which either side can change), its
  battery level and charging, Wi-Fi and mobile signal strength, network type and whether Bluetooth is
  on.
- Media: what plays on the phone (app, title, artist, album, length, position, playing or paused, and
  the cover art), and the play, pause, skip and seek commands you give on the PC.
- Photos: when you open Photos on the PC, the list of photos, screenshots and videos on the phone
  (id, date, size, type, and a video's length), the thumbnails it shows, the full pictures and
  videos you preview, open, copy, save or drag out, and your delete requests (Android asks on the
  phone before deleting). A new photo, screenshot or video is announced to the PC.
- Messages: when you open Messages on the PC, your SMS conversations (number, contact name, last
  message, date, unread count), the messages of the conversation you open with their MMS pictures,
  new messages as they arrive, and the SMS you send from the PC.
- Calls: your call history (number, contact name, type, date, length), contact names and numbers that
  match what you search for, the number you dial, and the state of a call with the caller's number
  and name, with your Answer, Decline and End. The call's sound stays on the phone.
- Phone storage: when you browse the phone's files from the PC, folder listings (names, sizes,
  dates), the files you preview, open, copy or upload, and your rename, new-folder and delete
  requests (deleted items go to a ".Duet recycle" folder on the phone). A preview downloads the
  file to Duet's cache on the PC (only the first 256 KB of a text file); Duet asks first when it is
  over 300 MB.
- Clipboard: "Clipboard sync" chooses what goes across by itself: Off, PC to phone, Phone to PC or
  Both ways (the default). PC to phone, text you copy on the PC goes to the phone at once. Phone to
  PC, automatic copying is off while "Safe for banking apps" is on (the default); when it is off,
  text goes to the PC when you copy while Duet control or the hands-free extras are on, otherwise
  when you open Duet. In every mode, what you send on purpose ("Copy to PC" in the text selection
  menu of other apps, Send clipboard, sharing text to Duet, Ctrl+V or copy in the mirror window)
  goes across. Copied pictures follow the same rules as text, scaled down to fit 1 MB.
  **Private clips are sent too.** A clip that an app marks private (as password managers do on the
  PC, and as Android marks sensitive clips on the phone) follows the same rules as any other clip,
  so with PC to phone sync on, a password you copy on the PC reaches the phone. Duet carries the
  mark across: the receiving side keeps the clip out of Windows' clipboard history and cloud
  clipboard, or marks it sensitive on Android, and Duet leaves its content out of its own messages
  and its log. If you do not want that, set Clipboard sync to a mode without that direction.
- Apps: while Apps is on, the name, package name and icon of each app on the phone that has a
  launcher icon, so you can open it from the PC. The PC holds the list and the icons in memory only.
  Opening an app uses scrcpy over Wi-Fi, which shows it in a window on the PC.
- Files: the files you choose to send, with their names, sizes and types.
- Ring and lock: requests to ring the phone or the PC and to lock the PC, and whether each is
  ringing.
- PC media: what plays on the PC in apps that Windows shows in its own media controls (title, artist,
  playing or paused, and the cover art; no cover art while saving mobile data), and which media or
  volume key you tap on the phone. The PC presses that key, and neither side keeps a record.
- Mods (only those you add and switch on at the PC): what they show, and what you press or write in
  them on the phone (see below).
- Open on PC: the web link you share to "Open on PC" on the phone, and whether the PC opened it.
  The link is sent only after you tap Open in Duet's confirmation, which shows the PC's name and
  the link's address. The PC opens it in your default browser, only while it is unlocked, and the
  browser then loads the page like any link you click. Duet does not log or store the link.
- State: whether the phone screen, PC screen, PC sound, audio, camera and ringing are running (and
  the PC's list of monitors while PC screen is allowed, and whether the lock screen option is
  available), the phone's Bluetooth state, and which of the optional one-time grants the phone
  holds.

## Mods

A mod adds something to Duet, such as the switches of another app or your coding agents. Duet comes with
none. You add and switch on each one at the PC, and its page shows first what it may do.

- **What a mod can learn from Duet**, only when its page says so: the phone's name and battery and whether
  and how it is connected, what plays on the phone (app, title, artist and album), and whether the phone
  looks at the PC's screen.
- **What a mod can do through Duet**, only when its page says so: open a web page in your browser, show a
  notification on the PC or the phone, ring the phone, put a text on the phone's clipboard, and send a
  file to the phone, which Duet asks you about each time.
- **What goes to the phone:** the name of each mod that is on, how it stands, its buttons and whether they
  are on, and, when the phone shows them, the content of its widgets and pages and its notifications. The
  mod decides what is in them. What you press or write there goes back to the mod on the PC. It travels
  between your two devices like the rest of the session. Duet does not log it.
- **What a mod does by itself:** a mod that runs a program has all the rights of your Windows account. It
  can read your files and use the internet like any program you install, and Duet cannot see or limit
  that. Its maker says what it does with your information. A mod for an app that is already on your PC runs
  nothing: Duet asks that app on the same PC, never over the network.
- **What is kept:** mods, their settings, what they save and which ones you switched on are in
  `%LOCALAPPDATA%\Graphite\mods`, which the other Graphite apps that take mods share. For the texts you
  send from the phone it holds the random names, and for up to a day the mod's answers. Passwords and keys
  you give to a mod are in the Windows Credential Manager.
- **What goes to the internet:** when you open the Mods page, Duet downloads the list of mods from GitHub,
  and once a day while a mod from it is on. For each mod you added from another GitHub repository it
  asks GitHub about that repository then too. "Add from GitHub" asks GitHub about the repository you name, and
  adding or updating a mod downloads it from the address in the list or from GitHub. These requests say
  `graphite-mods` and nothing about you, and the server sees your IP address as with any download.

If "Agents on your phone" was on in Duet 3.0, Duet downloads the Agents mod after the update and keeps it
on, and gives it the list of folders that your agents used lately, which Duet had kept until then. What
that mod shows and does is described
[on its page](https://github.com/Project-Graphite/modules/tree/main/mods/agents).

## What each device stores

On the PC, in %LOCALAPPDATA%\Duet, for your Windows account only:

- settings.json: your Duet settings, including the custom Away address if you entered one, the
  interface size, where the window was, the package names of the apps you pinned or opened lately,
  and the ids of phones on which the optional extras were
  set up. If you joined a relay: its address, the PC's id there, the PC's key for it, encrypted for
  your Windows account with DPAPI, and the phone's public key for it.
- away-mapping.json, only while Duet has a port forward on your router: the external port, and the
  PC's local address and port it points at.
- trust.json: the paired phone's id, name, model, manufacturer, certificate fingerprint, its last
  network address and Bluetooth address, whether it is allowed to view and control this PC, and the
  pairing token, encrypted for your Windows account with Windows Data Protection (DPAPI).
- logs\duet.log: a technical log, kept to about 1 MB plus one older file (duet.log.old). It records
  operations and their outcome: when connections, streams and transfers start and end and why, the
  network address and port used, error types and codes, the phone's name, and the adb commands
  Duet runs with their output, with device serial numbers masked to their last four characters.
  Output from showing the screen over USB can include the phone's model. The log does not contain notification text,
  clipboard text, file names, message text, phone numbers, contacts, photos, tokens, or the screen, audio
  or camera content. A mod can write lines of its own to it, up to 400 characters each.
- updates: the latest downloaded update, deleted once it is no longer newer.
- cache: app icons, photo thumbnails, the photos and phone files you opened, callers' contact
  pictures and MMS pictures, kept so they do not travel twice or so a pop-up can show them; the
  oldest are deleted once it passes 256 MB. The pictures, videos, audio, text and PDFs you previewed
  are kept there too, up to 2 GB for each phone, least recently used deleted first; a larger preview
  is deleted when you close it. Forgetting a phone deletes its part of the cache. Deleting the folder
  is safe.
- Downloads\Duet: files you receive from the phone.

For everyone on the PC, written by setup and by Duet's service with administrator rights: the
Windows Firewall rule "Duet Away", the `DuetHost` service entry, and under
`HKLM\SOFTWARE\ProjectGraphite\Duet` whether the lock screen option is on and what the service
changed in Windows' Ctrl+Alt+Del policy so it can put it back. None of it holds personal data.

Duet draws its pop-ups itself, for phone notifications too. It does not use Windows notifications, so
Windows does not keep them in its notification centre. Where pop-ups show and how long they stay is
in `%LOCALAPPDATA%\Graphite\notifications.json`, which Lattice, Beacon and Slate share; it holds no
notification. Duet keeps the last 100 notifications, and the conversations, call history, photo list
and folder listings it shows, in memory only, and forgets them when it quits.

On the phone, in Duet's private app storage:

- Duet's settings, whether you agreed on the "Before you share" page, and a random id for this
  install.
- For each paired PC: its id, its name, a SHA-256 hash of the pairing token (not the token),
  whether Away mode is on for it and the addresses, and the relay, the PC gave for reaching it away
  from home.
- While scrcpy over Wi-Fi is showing the screen: the values Developer options, USB debugging and
  wireless debugging had before, so Duet can put them back.
- The phone's TLS key, and a key for each relay a paired PC uses, held in the Android Keystore.
- The names of the mods that are on at the PC, and what their widgets and pages last showed, at most 40
  of them, so you can read it while the PC is away. It is deleted for a mod that is switched off or
  removed, and for all of them when you connect to another PC or unpair this one.
- Messages you wrote in a mod that keeps them, such as to an agent, and that it doesn't show yet, at most
  the last 40. They are deleted when it shows them, when you discard them or when you unpair the PC.
- Which notifications of mods you had, as their names and not their text, so that one you closed
  doesn't come back.
- Files you receive from the PC are saved to Downloads/Duet.

Duet for Android opts out of Android's cloud backup and device-to-device transfer, so its settings
and pairings do not leave the phone that way. It writes short technical messages to the phone's
system log (tag "Duet") about sessions, streams and pairing, with the PC's random id and why they
ended; these contain no notification, clipboard, screen, audio, camera or mod content.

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
- Photos and videos (optional): to list photos, screenshots and videos for the PC. With "Allow
  limited access" the PC sees only the photos and videos you chose.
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
- Install unknown apps (asked at the first update, unless the optional grant below was given): to
  install the new version your PC sends. On Android 12 or later, Duet also asks Android to install
  its updates without asking you again.
- Exact alarms: granted at install. Android 17 requires it before Duet can ring the phone for the PC
  from the background. Duet sets no alarms.
- Biometric authentication: declared so Android can ask for your screen lock or fingerprint when
  you open Duet, if "Lock Duet" is on in Settings (it is off by default). Android handles the
  check; Duet never sees fingerprint or other biometric data.
- Internet access, foreground services for the connection, the camera and screen sharing, starting
  after the phone restarts, keeping Wi-Fi and the phone awake while Duet works, network state and
  Wi-Fi multicast: granted at install, used to make the connection and keep it alive.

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
  turn off USB debugging when you ask it to under "Safe for banking apps", once, to turn wireless
  debugging on and off for phones set up with Duet 1.0 or 1.1, and, when you open an app on the PC
  or "Show screen with" is set to scrcpy over Wi-Fi, to turn Developer options, USB debugging and
  wireless debugging on while those windows are open and put all three back as they were afterwards (also after a lost connection
  or a restart). A setting that was on before stays on, and one you switch off yourself during a
  mirror stays off. While those are on, the phone accepts adb connections from computers you have
  already authorised, on the Wi-Fi networks you allowed for wireless debugging.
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
Bluetooth and paired Bluetooth devices (and, while Away mode is on, a listening port for the paired
phone and your router's UPnP service), plays audio (including an alarm sound when the phone rings
the PC), opens its own window for the phone's screen, offers the Duet camera to apps on Windows 11,
locks the PC when the phone asks, reads basic facts about the PC (name, Windows version, battery,
uptime, and for PC status its processor use, memory, free disk space, network type and the time
since the last input), watches whether the PC locks or sleeps, and can add a shortcut to your
Startup folder. While "Allow this phone to view and control this PC" is on and the phone starts a
PC screen session, it captures the chosen monitor, captures the sound the PC is playing while Sound
is on, and sends the phone's mouse, scroll and keyboard input to your Windows session. It
runs or asks the mods you switched on (see Mods). It keeps the
last 10 texts that crossed between the devices in memory for "Recent text", without the private ones,
until you clear the list, forget the phone or quit Duet. For showing the screen over USB,
scrcpy over Wi-Fi and the hands-free extras it runs its own copy of adb, which lists the Android
devices connected by USB.

Setup installs a Windows service, `DuetHost` (DuetService.exe), disabled. It is enabled only while
"Also at the lock screen and administrator prompts" is on. It then runs with system rights, talks
only to the installed Duet of the person signed in at the PC, over local pipes and never over the
network, and during a PC screen session starts a helper (DuetDesktopHost.exe) that captures the
screen and passes on the phone's input on the lock screen, sign-in screen and administrator
prompts. To let the phone send Ctrl+Alt+Del it may change Windows' `SoftwareSASGeneration` policy,
and puts the old value back when you turn the option off or uninstall Duet, unless something else
changed it since. The service and the helper store and send nothing themselves.

## Connections to anything else

By default, Duet connects to nothing but the paired device:

- The two apps talk directly to each other over the local network or Bluetooth. Only when Away mode
  is on and no local connection is available does the phone connect to the PC over the internet,
  directly or through the relay you joined (see Away mode). While Away mode connects directly, the
  PC also talks to your router on the local network to open and close the port.
- If you joined a relay, both apps connect to it while Away mode is on: the PC all the time, the
  phone when it is away.
- When you use mods, Duet for Windows downloads the list of mods and the mods you add from the internet, and
  talks to them on the same PC (see Mods). What a mod connects to by itself is up to the mod.
- Duet's copy of adb runs a local server on this PC (port 5038) and talks to the phone over USB,
  over the local network while scrcpy over Wi-Fi shows the screen, or once over the local network
  for phones set up with Duet 1.0 or 1.1.
- The buttons that open the releases page, or a legal document missing from the install, open
  <https://github.com/Project-Graphite/duet> in your web browser, and the setup shows the releases
  address as a QR code to scan with the phone. Those connections are your browser's, under GitHub's
  privacy policy, not Duet's.

Apart from updates (below), mods (above) and the connection between your two devices when you switch Away mode on,
neither app sends anything over the internet.

## Updates

While "Check for updates automatically" is on (it is on by default), Duet for Windows asks GitHub
for the latest Duet release a minute after it starts and every 12 hours; "Check now" asks at once.
After an automatic check it downloads a newer release from GitHub; after "Check now" it shows the
new version and its notes and downloads only when you choose "Download and install". It checks
each file against the checksum GitHub publishes. Each request is an ordinary HTTPS request whose User-Agent carries Duet's version;
nothing else is sent, and GitHub sees your IP address as with any download. Turning the setting off
stops the automatic checks. The phone never contacts the internet for updates: it gets them only
from the paired PC, over the encrypted link.

## Removing everything

- Unpair: forget the phone in Duet's settings on the PC, or forget the PC on the phone.
- If you joined a relay, choose Leave in Duet's settings on the PC before uninstalling, so the relay
  deletes your name, devices and usage.
- Turn Away mode off before uninstalling, so Duet removes the port forward from your router. If you
  forwarded a port by hand, remove it in the router.
- Remove your mods on the Mods page before uninstalling, with "Delete its settings and what it saved too",
  which also deletes the passwords you gave them. Otherwise they stay in %LOCALAPPDATA%\Graphite\mods, which
  other Graphite apps may still use.
- Uninstall Duet for Windows in Windows Settings, then delete %LOCALAPPDATA%\Duet and, if you wish,
  Downloads\Duet. Uninstalling removes the service, puts the Ctrl+Alt+Del policy back and removes
  the firewall rule.
- Uninstall Duet for Android like any app. That removes its settings, pairings, key and grants.
  Received files stay in Downloads/Duet until you delete them.
- If you turned on USB debugging or wireless debugging for Duet yourself, you can turn them off in
  Developer options. What Duet turns on for scrcpy over Wi-Fi it turns off again itself.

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
