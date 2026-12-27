# Features

This page describes the behaviour, limits and settings of each Duet feature. Each feature can be switched off on the phone under Settings, **Sharing**, or with **Only selected features** on the PC, which removes it from both apps.

## Navigation

| App | Layout |
| :--- | :--- |
| Duet for Windows | The menu on the left has Home, Messages, Calls, Notifications, Photos, Files, Apps, Mods and Settings. The phone's name above it opens the **Phone** page, with the clipboard, Do Not Disturb, the hands-free extras and the phone's details. Screens, Audio and Camera open from the arrow on their tile on Home. Search is at the top right |
| Duet for Android | Tabs: **Home**, up to two enabled [mod](mods.md) pages, and **Settings**. Home controls the PC and shows updates from it. **Sharing**, in Settings, controls what the phone shares with the PC |

Both apps show the most common settings up front. Additional settings are under **More options**.

### Home on the PC

- Six tiles: the phone's screen, its sound, its camera, **Ring phone**, **Do Not Disturb** and **Clipboard**. A tile that is on is highlighted and shows its state, such as **Ringing the phone** or **Alarms only**.
- **What's new** is one list of texts, calls and notifications, newest first. A ringing call, a ringing device and a camera in use stay at the top with their buttons.
- Click a text or notification to read it in full, reply or use its actions. The newest unread text opens automatically, ready for a reply.
- The phone's media player, recent photos and file transfers appear beside the list when the window is wide enough. Drop files anywhere in the window to send them.
- Below 900 pixels the menu folds into icons.

### Home on the phone

- The PC's name and connection are at the top. Tap them for the ways to reach the PC (Wi-Fi, Bluetooth and internet), Away mode, mobile data and **Disconnect**.
- Pending [mod](mods.md) prompts appear first, such as a coding agent's question with its response buttons.
- **PC screen** shows the PC's display layout. Tap a display to view and control it. With **Show small pictures of the displays on the phone** enabled on the PC, each display shows a live preview.
- Four quick-action buttons send files, send the clipboard, ring the PC and lock it.
- Buttons from active mods.
- What the PC is playing, with media controls. Tap the speaker button for volume controls.
- Mod widgets, the latest file transfer, and the PC's status (active, idle or locked) with CPU, memory, drive and battery. Tap the status row for full PC details.

### Sharing on the phone

- Each row is one thing the PC can use, with a switch. Tap a row for its state, its buttons and its settings.
- Missing permissions are requested at the top, and the affected row shows that it is waiting for access.

## Phone screen

Shows the phone's screen in a window on the PC and accepts mouse and keyboard input.

- Methods: Duet's own stream, scrcpy over Wi-Fi and scrcpy over USB. The scrcpy release is pinned and shipped with the Windows app.
- Settings: smoothness (`Auto`, 30, 60, 90, 120 frames a second), size (1280, 1920, 2560, native) and quality (Saver, Balanced, High). **Keep the phone display dark** is available in both scrcpy modes.
- Android asks for permission each time the screen starts, unless the hands-free extras are set up.
- scrcpy over Wi-Fi needs Android 11 or later and the hands-free extras. While it runs, the phone turns Developer options, USB debugging and wireless debugging on and restores all three afterwards.
- Screenshots (`F12` in the window) are saved to `Pictures\Duet` and copied to the clipboard. Recordings (`Shift+F12`) are saved to `Videos\Duet`. When using scrcpy, recording is supported, while screenshots require the Duet method. The same actions are in the **Capture** panel and the tray menu.
- Over Away mode, video is limited to 1280 pixels, 30 frames a second and 3 Mbit/s, or less with **Save mobile data**.

## Apps

Opens an app from the phone in its own window on the PC, on a separate display, so the phone's screen stays free.

- The **Apps** tab lists apps that have a launcher icon: pinned apps first, then recently opened ones, then the rest alphabetically. Click an app or press `Enter` to open it, right-click or press `Ctrl+P` to pin it, and use `Ctrl+K` to search by name.
- Several apps can be open at once alongside the phone's screen and audio. Selecting an already open app brings its window to the front. Closing a window ends its virtual display.
- Needs Android 11 or later, the hands-free extras and the same Wi-Fi, like scrcpy over Wi-Fi. Wireless debugging stays on until the last scrcpy window closes.
- The window has no sound of its own; use **Phone audio** to hear the app.
- The tab is not shown when the phone runs a Duet without this feature.

## PC screen

Shows the PC's screen on the phone and accepts touch and keyboard input. Off by default.

- Enabled only on the PC with **Allow this phone to view and control this PC**. The setting is tied to the current pairing and cannot be written from the phone.
- The PC shows an always-on-top indicator with a **Stop** button while the screen is viewed.
- A session ends, and held keys and buttons are released, on Stop, switch-off, disconnect, unpair, lock, sleep or a secure desktop. After a dropped connection the phone tries to resume for up to 30 seconds.
- **Show small pictures of the displays on the phone** (off by default, only on the PC) keeps a small picture of each display on the phone's Home: every 4 seconds on Wi-Fi and once a minute otherwise, only while Home is open and the PC is unlocked. The PC shows no indicator for these pictures.
- Input modes: **Trackpad** and **Touch**. Both a full PC keyboard (function keys, arrows, Home, End, Page Up, Page Down) and the phone keyboard are available, with **Live**, **Preview** and **Compose** typing modes. Because the phone keyboard can learn from what you type, use Duet's built-in full PC keyboard for passwords.
- Sleeping displays wake up when the phone opens PC screen and stay awake during the session. A sleeping PC cannot be reached.
- All displays appear together by default. Use the session menu to select or hide displays, or switch between **Fit all displays** and **Fit to screen**.
- Defaults on a new install: **Saver** quality and 30 frames a second.
- **PC sound**: while a session runs and **Sound** is on in the viewer (default), the PC's default output is also played on the phone. The PC's speakers are not muted.
- **Also at the lock screen and administrator prompts** (off by default, needs administrator approval) lets a session continue on the lock screen, sign-in screen and administrator prompts through the `DuetHost` service. See [Architecture](architecture.md).

## Phone audio

Plays the sound that apps on the phone produce on the PC.

- Routes: Wi-Fi, Bluetooth, and scrcpy over Wi-Fi (uncompressed, needs Android 11 or later and the hands-free extras). `Auto` prefers paired Bluetooth and uses Wi-Fi otherwise.
- Wi-Fi audio is compressed. The volume slider on either device controls playback, and the two stay in sync.
- Phone audio stops automatically after 5 minutes of silence.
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
- Duet uses pop-up cards from [the shared notifications module](https://github.com/Project-Graphite/modules/tree/main/notifications) instead of Windows notifications. Lattice, Beacon and Slate share the same cards and screen position. Drag any card to move them, or configure their position and duration under **Settings › More options**. Cards still appear while Windows Do Not Disturb is on.

## Messages

Reads and sends SMS from the PC. Needs the SMS permission (Android may require **Allow restricted settings** for Duet first). MMS pictures are shown; Duet does not send MMS and cannot send RCS chats. A pop-up with a reply box shows new messages.

## Calls

Shows call history, searches contacts, and lets you place, answer and end calls.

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

- **Through a relay:** a small server that you, or someone who invites you, runs. It works on any network, without a public address or router port forwarding. Open the invite link on the PC, choose **Open in Duet**, then **Join**. The paired phone joins automatically. To run one, see the [relay guide](https://github.com/Project-Graphite/duet/tree/main/relay#readme).
- **Directly:** the PC listens on TCP port 47824 and asks the router through UPnP for a port forward. Settings shows whether the PC can be reached. A custom address (host name or IP, optional port) can be entered. With a relay this is optional, under **Connect directly too**.

In both cases:

- Pairing, discovery, hands-free setup, scrcpy over USB, scrcpy over Wi-Fi and delivering updates to the phone need the same local network.
- Video is limited to 1280 pixels, 30 frames a second and 3 Mbit/s, and PC sound is compressed.

### Sharing a relay

The owner of a relay sees **Invite someone** and the list of people in Duet on the PC, under Settings, **Use Duet anywhere**.

- **Create link** makes an invite for one person. It works once, for one day.
- The list shows each person's name, when they were last online and how much data they used this month. **Remove** ends their access at once.
- People cannot see each other or each other's devices. Choose **Leave** to disconnect from the relay.

## Changing networks

Duet stays connected when the phone moves between Wi-Fi and mobile data. Needs Away mode and Duet 2.17 or later on both devices.

- The phone screen, the camera, the PC screen and PC sound continue after a short pause. File transfers continue where they stopped. Messages, clipboard text and notifications sent during the switch arrive once and in order.
- Both apps show **Switching networks…** when the switch takes longer than 2 seconds. After 30 seconds without a route the session ends.
- **Use Away on mobile data** on the phone decides whether Duet connects over mobile data at all.

## Save mobile data

On by default; changed on the phone's Home, after a tap on the PC's name. Applies when Away mode runs over mobile data or another metered network.

- Video is limited to 960 pixels, 20 frames a second and 1 Mbit/s.
- Copied images, album art and app icons are not synced automatically. Files and images you send manually still go through.
- The devices check the connection every 90 seconds instead of every 45, so the phone's radio wakes less often.
- On Android 10 or later the setting shows how much mobile data Duet used this month.

## Global shortcuts, tray and Quick Settings

- Global shortcuts work from anywhere in Windows. See [Keyboard shortcuts](reference/shortcuts.md).
- Android Quick Settings tiles: PC screen, Send clipboard, Ring PC, PC connection and a [mod](mods.md) button.
- Android widgets: PC media controls, quick actions and connection status.
- Each paired PC appears in Android's share sheet (Direct Share).
- Arabic is available on Android through the per-app language setting.

## Hands-free extras

Optional permissions granted once over USB with adb (`PROJECT_MEDIA`, `SYSTEM_ALERT_WINDOW`, `WRITE_SECURE_SETTINGS`, and optionally `REQUEST_INSTALL_PACKAGES`, Do Not Disturb access and `MANAGE_EXTERNAL_STORAGE`). They let the screen, audio and camera start without Android's sharing dialog, enable scrcpy over Wi-Fi and let Duet turn its accessibility service on only when needed. Set up under **Phone**, **Hands-free extras**.

## Mods

Mods extend Duet with extra features, such as controls for other apps on your PC or coding agents. None are enabled until you turn them on. See [Mods](mods.md).

- **Mods** in the PC menu lists installed and available mods. **Add from GitHub** accepts a repository URL and previews the release before installing.
- A mod's page shows its features, permissions, settings, version and source, along with a **Remove** option.
- Mod buttons appear on the phone's Home and in `Ctrl+K` search, and one button can be assigned to a widget action and a Quick Settings tile. Mods can also provide widgets, pages and notifications. See [What the phone shows](mods.md#what-the-phone-shows).
- Coding agents are supported through the **Agents** mod, which works with [Beacon](https://github.com/Project-Graphite/beacon) and [Lattice](https://github.com/Project-Graphite/lattice). If **Agents on your phone** was enabled in Duet 3.0, Duet downloads and enables the mod automatically.

## Duet control (accessibility service)

Optional service on the phone that taps, swipes, scrolls, presses Back, Home and Recent apps, and types, copies and pastes while the PC shows the phone screen with control. It acts only on input from the paired PC during a screen session.

## Lock Duet

On the phone, **Lock Duet** (off by default) asks for the screen lock or fingerprint when Duet is opened again.
