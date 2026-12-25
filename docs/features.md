# Features

This page describes the behaviour, limits and settings of each Duet feature. Each feature can be switched off on the phone under Settings, **Sharing**, or with **Only selected features** on the PC, which removes it from both apps.

## Navigation

| App | Layout |
| :--- | :--- |
| Duet for Windows | The menu on the left has Home, Messages, Calls, Notifications, Photos, Files, Apps and Settings. The phone's name above it opens the **Phone** page, with the clipboard, Do Not Disturb, the hands-free extras and the phone's details. Screens, Audio and Camera open from the arrow on their tile on Home. Search is at the top right |
| Duet for Android | Tabs: **Home**, **Agents** while the PC offers them, and **Settings**. Home controls the PC and shows what came from it. **Sharing**, in Settings, lists what the PC can use from the phone |

Both apps show the settings that most people change. The rest is under **More options**.

### Home on the PC

- Six tiles: the phone's screen, its sound, its camera, **Ring phone**, **Do Not Disturb** and **Clipboard**. A tile that is on is highlighted and shows its state, such as **Ringing the phone** or **Alarms only**.
- **What's new** is one list of texts, calls and notifications, newest first. A ringing call, a ringing device and a camera in use stay at the top with their buttons.
- Click a text or notification to read all of it, reply or use its buttons. The newest unread text opens by itself, ready for a reply.
- What the phone is playing, the latest photos and the file transfers are beside the list, or left out in a narrow window. Drop files anywhere in the window to send them.
- Below 900 pixels the menu folds into icons.

### Home on the phone

- The PC's name and connection are at the top. Tap them for the ways to reach the PC (Wi-Fi, Bluetooth and internet), Away mode, mobile data and **Disconnect**.
- An agent's waiting question comes first, with its answers.
- **PC screen** draws the PC's displays as they stand on the desk. Tap one to open PC screen on it. With **Show small pictures of the displays on the phone** on at the PC, each one shows what is on it.
- Four buttons send files, send the clipboard, ring the PC and lock it.
- With the [Stagehand mod](#stagehand) on, its shortcuts while Stagehand runs: **Lights**, **Screens** and **Everything off**.
- What the PC is playing, with its media buttons. The speaker button shows the volume keys.
- Up to three agents that are at work, the last file that went across, and whether the PC is in use with its CPU, memory, drive and battery. Tap that row for the PC's details.

### Sharing on the phone

- Each row is one thing the PC can use, with a switch. Tap a row for its state, its buttons and its settings.
- A missing permission is asked for at the top, and its row says that it is waiting.

## Phone screen

Shows the phone's screen in a window on the PC and accepts mouse and keyboard input.

- Methods: Duet's own stream, scrcpy over Wi-Fi and scrcpy over USB. The scrcpy release is pinned and shipped with the Windows app.
- Settings: smoothness (`Auto`, 30, 60, 90, 120 frames a second), size (1280, 1920, 2560, native) and quality (Saver, Balanced, High). **Keep the phone display dark** is available in both scrcpy modes.
- Android asks for permission each time the screen starts, unless the hands-free extras are set up.
- scrcpy over Wi-Fi needs Android 11 or later and the hands-free extras. While it runs, the phone turns Developer options, USB debugging and wireless debugging on and restores all three afterwards.
- Screenshots (`F12` in the window) are saved to `Pictures\Duet` and copied to the clipboard. Recordings (`Shift+F12`) are saved to `Videos\Duet`. With scrcpy, only recording works. The same actions are in the **Capture** panel and the tray menu.
- Over Away mode, video is limited to 1280 pixels, 30 frames a second and 3 Mbit/s, or less with **Save mobile data**.

## Apps

Opens an app from the phone in its own window on the PC, on a separate display, so the phone's screen stays free.

- The **Apps** tab lists the apps that have a launcher icon: pinned ones first, then those opened lately, then the rest by name. Click one or press `Enter` to open it, right-click or press `Ctrl+P` to pin it. `Ctrl+K` finds apps by name.
- Several apps can be open at once, next to the phone's screen and audio. Opening an open app brings its window forward. Closing a window ends its display.
- Needs Android 11 or later, the hands-free extras and the same Wi-Fi, like scrcpy over Wi-Fi. Wireless debugging stays on until the last scrcpy window closes.
- The window has no sound of its own; use **Phone audio** to hear the app.
- The tab is not shown when the phone runs a Duet without this feature.

## PC screen

Shows the PC's screen on the phone and accepts touch and keyboard input. Off by default.

- Enabled only on the PC with **Allow this phone to view and control this PC**. The setting is tied to the current pairing and cannot be written from the phone.
- The PC shows an always-on-top indicator with a **Stop** button while the screen is viewed.
- A session ends, and held keys and buttons are released, on Stop, switch-off, disconnect, unpair, lock, sleep or a secure desktop. After a dropped connection the phone tries to resume for up to 30 seconds.
- **Show small pictures of the displays on the phone** (off by default, only on the PC) keeps a small picture of each display on the phone's Home: every 4 seconds on Wi-Fi and once a minute otherwise, only while Home is open and the PC is unlocked. The PC shows no indicator for these pictures.
- Input modes: **Trackpad** and **Touch**. A full PC keyboard (function keys, arrows, Home, End, Page Up, Page Down) and the phone keyboard are available. **Typing** modes: **Live**, **Preview** and **Compose**.
- Displays that sleep wake up when the phone opens the PC screen and stay on while it is open, also when Stagehand's **Everything off** turned them off. A PC that sleeps itself stays out of reach.
- All displays appear in one picture. The session menu selects a display, leaves one out or chooses **Fit all displays**. **Fit to screen** is available.
- Defaults on a new install: **Saver** quality and 30 frames a second.
- **PC sound**: while a session runs and **Sound** is on in the viewer (default), the PC's default output is also played on the phone. The PC's speakers are not muted.
- **Also at the lock screen and administrator prompts** (off by default, needs administrator approval) lets a session continue on the lock screen, sign-in screen and administrator prompts through the `DuetHost` service. See [Architecture](architecture.md).

## Phone audio

Plays the sound that apps on the phone produce on the PC.

- Routes: Wi-Fi, Bluetooth, and scrcpy over Wi-Fi (uncompressed, needs Android 11 or later and the hands-free extras). `Auto` prefers paired Bluetooth and uses Wi-Fi otherwise.
- Wi-Fi audio is compressed. The volume slider on either device controls playback, and the two stay in sync.
- Phone audio stops after 5 minutes in which nothing played.
- Android requires the record audio permission to capture other apps' output. The microphone is not used.
- The phone's media player (title, artist, album, cover art, position) is shown on the Audio page with play, pause, skip and seek.

## Camera

Offers the phone's camera as a webcam to Windows apps.

- Needs Windows 11 and the **Offer the phone as a camera on this PC** installer option (registers `DuetCamera.dll`).
- Settings: back or front camera, orientation (`auto`, `landscape`, `portrait`), quality and frame rate.
- Video only; no sound.

## Notifications

Shows the phone's notifications on the PC.

- Needs notification access on the phone. Ongoing notifications, notifications without a title and text, group summaries and Duet's own are not sent.
- Each notification carries its action titles (for example Reply or Archive); an action or reply typed on the PC is run on the phone.
- Per-app choice: `Off`, `Feed` or `Banner`. A banner is a pop-up on the screen with the buttons and the reply field of the notification.
- The PC keeps the last 100 notifications, in memory only. When the devices connect, the list is matched to the notifications on the phone.
- On the phone, **Quiet hours** and **Mute by keyword** keep matching notifications off the PC.
- Duet does not use Windows notifications. Every pop-up is a card from [the shared notifications module](https://github.com/Project-Graphite/modules/tree/main/notifications), which Lattice, Beacon and Slate use too, so all of them share one place on the screen. Drag a card to move them, or choose the place and the time under **Settings › More options**. The cards show while Windows' Do Not Disturb is on, too.

## Messages

Reads and sends SMS from the PC. Needs the SMS permission (Android may require **Allow restricted settings** for Duet first). MMS pictures are shown; Duet does not send MMS and cannot send RCS chats. A pop-up with a reply box shows new messages.

## Calls

Shows the call history, searches contacts and places, answers and ends calls.

- An incoming call shows a card on the PC with the caller's photo, name and number and **Answer on phone**, **Decline**, **Silence ringer** and **Decline with a message**. A missed call stays on the card with **Call back** and **Message**.
- **Silence ringer** needs Do Not Disturb access on the phone.
- The call's sound stays on the phone.

## Photos

Lists the phone's photos, screenshots and videos on the PC, with thumbnails and previews, and announces new ones. Deletion requests are confirmed by Android on the phone. With limited photo access on Android, only the photos and videos chosen are listed.

## Files

Browses and previews the phone's storage and sends files in both directions.

- Needs **All files access** (Android 11 or later). `Android/data` and `Android/obb` are not reachable.
- Files from the phone are saved to `Downloads\Duet`; files from the PC are saved to `Downloads/Duet` on the phone.
- A preview downloads the file to the PC cache (the first 256 KB of a text file). Duet asks first when the file is over 300 MB.
- Deleted items on the phone go to a `.Duet recycle` folder.
- Send from File Explorer through the **Send to** menu or the optional right-click entry, or by dropping files on the window.

## Clipboard

Synchronises text and pictures.

- **Clipboard sync**: `Off`, `PC to phone`, `Phone to PC`, `Both ways` (default).
- Phone to PC automatic copying is off while **Safe for banking apps** is on (default). Manual sending always works: **Copy to PC** in the text selection menu, **Send clipboard**, sharing text to Duet.
- Pictures follow the same rules and are scaled to fit 1 MB.
- **Recent text** on the PC's **Phone** page keeps the last 10 texts that went across, to copy one again. It is held in memory only and leaves out private clips. **Clear** empties it.
- Clips that an app marks private are sent like any other clip. The receiving side keeps them out of Windows clipboard history and cloud clipboard, or marks them sensitive on Android.

## Phone status, Do Not Disturb, ring and lock

- The phone's battery, charging state, Wi-Fi and mobile signal, network type, Bluetooth state and Do Not Disturb mode are shown on the PC. Do Not Disturb can be changed from either device.
- **Ring phone** rings the phone from the PC; **Ring PC** and **Lock PC** do the reverse from the phone. The PC's ringing window has a **Stop** button.
- Home on Android shows whether the PC is in use, idle or locked, with its CPU, memory, drive and battery; a tap shows its free disk space, Windows version and uptime.

## PC media and Open on PC

- The phone shows the title, artist and cover of what the PC is playing, from any app that Windows shows in its own media controls.
- The buttons beside it press the PC's media and volume keys (play or pause, next, previous, volume up, down, mute), at most 10 a second.
- **Open on PC** is a share target on the phone. It shows the PC's name and the link's host, and only a tap on **Open** sends it. The PC opens `http` and `https` links of at most 2048 characters in the default browser, one attempt a second, only while it is unlocked.

## Away mode

Keeps the phone connected from another network. Off by default; switched on only at the PC, switched off from either device. Requires **Connect over** set to `Auto`.

There are two ways, and Duet can use both at once:

- **Through a relay:** a small server that you, or someone who invites you, runs. It works on any network, without a public address or a port on the router. Open the invite link on the PC, choose **Open in Duet**, then **Join**. The paired phone joins by itself. To run one, see the [relay guide](https://github.com/Project-Graphite/duet/tree/main/relay#readme).
- **Directly:** the PC listens on TCP port 47824 and asks the router through UPnP for a port forward. Settings shows whether the PC can be reached. A custom address (host name or IP, optional port) can be entered. With a relay this is optional, under **Connect directly too**.

In both cases:

- Pairing, discovery, hands-free setup, scrcpy over USB, scrcpy over Wi-Fi and delivering updates to the phone need the same local network.
- Video is limited to 1280 pixels, 30 frames a second and 3 Mbit/s, and PC sound is compressed.

### Sharing a relay

The owner of a relay sees **Invite someone** and the list of people in Duet on the PC, under Settings, **Use Duet anywhere**.

- **Create link** makes an invite for one person. It works once, for one day.
- The list shows each person's name, when they were last online and how much data they used this month. **Remove** ends their access at once.
- People can't see each other or each other's devices. **Leave** gives up your own place.

## Changing networks

Duet stays connected when the phone moves between Wi-Fi and mobile data. Needs Away mode and Duet 2.17 or later on both devices.

- The phone screen, the camera, the PC screen and PC sound continue after a short pause. File transfers continue where they stopped. Messages, clipboard text and notifications sent during the switch arrive once and in order.
- Both apps show **Switching networks…** when the switch takes longer than 2 seconds. After 30 seconds without a route the session ends.
- **Use Away on mobile data** on the phone decides whether Duet connects over mobile data at all.

## Save mobile data

On by default; changed on the phone's Home, after a tap on the PC's name. Applies when Away mode runs over mobile data or another metered network.

- Video is limited to 960 pixels, 20 frames a second and 1 Mbit/s.
- Copied images, album art and app icons are not sent by themselves. Files and images you send yourself still go through.
- The devices check the connection every 90 seconds instead of every 45, so the phone's radio wakes less often.
- On Android 10 or later the setting shows how much mobile data Duet used this month.

## Global shortcuts, tray and Quick Settings

- Global shortcuts work from anywhere in Windows. See [Keyboard shortcuts](reference/shortcuts.md).
- Android Quick Settings tiles: PC screen, Send clipboard, Ring PC, Everything off and PC connection.
- Android widgets: PC media controls, quick actions and connection status.
- Each paired PC appears in Android's share sheet (Direct Share).
- Arabic is available on Android through the per-app language setting.

## Hands-free extras

Optional permissions granted once over USB with adb (`PROJECT_MEDIA`, `SYSTEM_ALERT_WINDOW`, `WRITE_SECURE_SETTINGS`, and optionally `REQUEST_INSTALL_PACKAGES`, Do Not Disturb access and `MANAGE_EXTERNAL_STORAGE`). They let the screen, audio and camera start without Android's sharing dialog, enable scrcpy over Wi-Fi and let Duet turn its accessibility service on only when needed. Set up under **Phone**, **Hands-free extras**.

## Agents on your phone

Shows the PC's Beacon agent sessions (Claude Code, Codex, Antigravity, GitHub Copilot and external agents) on the phone's **Agents** page, with pending requests first. Off by default; switched on at the PC under Settings, **Agents on your phone**.

- **Requests:** approve, deny or answer them on the page or from their notification.
- **Conversation:** opening a Claude Code or Codex session shows its messages and the steps between them, read from the session's transcript on the PC. System text, the agent's thinking and tool output stay on the PC. For other agents the phone shows the last message and Beacon's step list. The info button shows the model, project, branch, tasks and latest steps.
- **With Lattice:** while [Lattice](https://github.com/Project-Graphite/lattice) is open on the PC with its **Duet** mod on (**Slate and Duet** in Lattice 0.10 and earlier), agents that run in it can be messaged and stopped from the phone, whichever agent it is. The info button in a conversation has **Show in Lattice on your PC**. New and continued sessions open there, Antigravity included, and the Agents page shows the plan limits that Lattice reads.
- **Messages:** a message to a Claude Code session outside Lattice goes through Beacon, which hands it over when the current turn ends. When Beacon can't wake a session, Duet continues it in a new terminal window on the PC with `claude --resume` or `codex resume`. A message written while the PC isn't connected is kept on the phone and sent when it connects.
- **New agent:** starts Claude Code or Codex in Lattice or in a new terminal window on the PC, in the project of a session that Beacon or Lattice knows. The phone can't choose another folder or program.

With **Notify me about agents** on (Settings on the phone, off by default), the phone says when a turn ends, fails or gets stuck, with **Reply** in the notification, and raises a notification for each pending request. It stays quiet while you are with your agents:

- **At the PC:** while the PC is unlocked and its keyboard or mouse was used in the last 2 minutes, the phone raises none of these, whichever window is in front. Once you leave, it raises the requests that still wait and the turns that ended after you last used the PC. Using the PC again takes them off the phone.
- **On the phone:** the conversation on the screen raises none about itself. A request that still waits when you leave the conversation raises one then.

## Stagehand

A personal mod for [Stagehand](https://github.com/Project-Graphite/stagehand), an app for one particular PC case. Off by default; switched on at the PC under Settings, **More options**, which shows the switch only where Stagehand is installed.

While Stagehand runs, the phone's Home has its **Lights**, **Screens** and **Everything off** shortcuts, and `Ctrl+K` on the PC finds them too. **Everything off** is also a widget action and a Quick Settings tile. While the switch is off, Duet doesn't look for Stagehand, and the phone shows none of this.

## Duet control (accessibility service)

Optional service on the phone that taps, swipes, scrolls, presses Back, Home and Recent apps, and types, copies and pastes while the PC shows the phone screen with control. It acts only on input from the paired PC during a screen session.

## Lock Duet

On the phone, **Lock Duet** (off by default) asks for the screen lock or fingerprint when Duet is opened again.
