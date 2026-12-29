# Changelog

All notable changes to Duet. Update both apps together: a release's Windows and Android apps are
made for each other.

## 3.3.1 - 2026-12-29

### Changed

- **More texts are short and plain,** in both apps: messages about files, texting, screen sharing, Away mode
  and mods.
- **The warning about administrator rights starts with what to do:** turn it on only on a PC you trust.

## 3.3.0 - 2026-12-28

### Changed

- **Shorter, clearer words everywhere,** in both apps: settings, menus, notices, errors and help. An error
  now says what happened in a few words, such as "Phone not connected".
- **The README and the docs are shorter** and name everything the way the apps do.

## 3.2.0 - 2026-12-27

### Added

- **Mods can run commands in a terminal.** The command runs in a terminal window on your PC, where you see it
  and can type in it. The page of a mod says so before you switch the mod on.
- **Mods can open pages that run on your PC,** such as `http://localhost:3000`, in your browser.

## 3.1.0 - 2026-12-27

### Added

- **Mods have a page of their own.** **Mods**, in the menu on the left, shows what is installed and what
  you can add. The page of a mod says what it brings and what it may do, in plain words, before you switch
  it on, and has its settings, its version and where it comes from, with **Update** and **Remove**.
- **Add a mod from GitHub.** Paste the address of a repository. Duet shows what it found before it adds
  anything.
- **Mods can bring programs, widgets, pages and notifications,** and use some of what Duet knows and does,
  such as your phone's battery or ringing it. A mod works in every Graphite app that takes mods, from
  one folder, `%LOCALAPPDATA%\Graphite\mods`. Duet for Android up to 3.0 shows only the buttons of a mod.
  See `docs/mods.md`.
- **Mods on your phone.** The pages of the first two mods are tabs beside Home, and their widgets are on
  Home, with what needs you first. Notifications have the mod's buttons, and you can answer in them.
  What a mod showed last stays readable while your PC is away.
- **Notify me about** each mod separately, in Settings on the phone, once it has sent a notification.
- **A mod tells you why it doesn't work,** when the app behind it isn't running, a setting is missing or it
  crashed.

### Changed

- **Agents are now a mod.** If **Agents on your phone** was on, Duet gets the Agents mod after the update
  and switches it on, with the projects your agents used lately. You don't have to do anything. If it was
  off, you can add it on the Mods page. Your phone keeps the choice of **Notify me about agents** and the
  messages that were still waiting to be sent.
- **The mods you had keep working** where they are, in `%LOCALAPPDATA%\Duet\mods`, Stagehand's too, and those
  that were on stay on. New ones appear without starting Duet again. After you change a file of a mod
  you put there yourself, it is off until you switch it on again.
- **Personal mods moved** from **More options** in Settings to the Mods page.

### Fixed

- **Your phone's keyboard is no longer in incognito mode on the PC screen.** Duet asked it not to learn
  from what you type there, so it left out your own words. For a password, use the **Full** keyboard,
  which is Duet's own.
- **Duet says when a VPN keeps it off your Wi-Fi.** Some VPNs block every device in your home while they are
  on, also for apps they leave out, and Duet then connected as if you were away without saying why. It now
  tells you to allow local network (LAN) traffic in the VPN.

### Removed

- **Agents on your phone** in Settings, and **Agents** under **Only selected features**. The Agents mod has
  its own switch on the Mods page.

## 3.0.0 - 2026-12-26

### Added

- **Mods of your own.** A small file in `%LOCALAPPDATA%\Duet\mods` puts the switches of an app on your
  PC on the phone's Home, in `Ctrl+K` and, for one of them, in the widget and Quick Settings. See
  `docs/mods.md`.

### Changed

- **Stagehand is now such a mod** and comes from Stagehand's own repository. Duet itself no longer
  knows Stagehand: copy `mods/duet/stagehand` from there into `%LOCALAPPDATA%\Duet\mods`, start Duet
  again and switch it on under **More options** in Settings. The **Everything off** Quick Settings tile
  has to be added again.
- The privacy policy lists every permission that Duet for Android holds, and it and the terms call the
  agents switch by its name, **Agents on your phone**.

### Fixed

- **Away mode connects through a relay.** The phone hung up as soon as the PC answered, and then stopped
  trying until Duet was restarted, so it never connected over mobile data or another Wi-Fi.

### Removed

- **The actions in the menu of Duet's taskbar button.** Showing the screen, playing audio, controlling
  media, sending the clipboard and ringing the phone keep their global shortcuts and their places in
  `Ctrl+K`.

## 2.25.0 - 2026-12-24

### Changed

- **The phone stays quiet about agents while you are at the PC.** It used to stay quiet only while the
  agent's own window was in front, so opening a browser was enough to get a notification for an agent you
  had just written to. Now it waits while the PC is in use, and tells you once you have left it for
  2 minutes or locked it: about requests that still wait, and turns that ended after you last used the PC.
- **No notification for the conversation you have open on the phone,** also when the agent asks something.
- **Stagehand has its own switch.** Its **Lights**, **Screens** and **Everything off** shortcuts are
  now off until you turn on **Stagehand** under **More options** in Settings. Without it, Duet never
  looks for Stagehand, and the phone has no **Everything off** button or tile. Duet offers the switch only
  where Stagehand is installed, and an update leaves it on there.
- **Duet says when Lattice is too new for it.** Under **Agents on your phone**, as it already did for
  Beacon, instead of trying to talk to it.

## 2.24.1 - 2026-12-24

### Changed

- **Pop-ups show while Do Not Disturb is on in Windows.** Do Not Disturb silences Windows' own
  notifications, so you can leave it on and still see Duet's cards. They still wait during a
  presentation, while the PC is locked and while its screen is off.

## 2.24.0 - 2026-12-24

### Changed

- **No more Windows notifications.** Everything Duet shows on the PC is now a card on the screen that
  looks and works the same as those of Lattice, Beacon and Slate: messages with a reply field, the
  phone's notifications, errors, screenshots and calls.
- **One place for all of them.** Drag a card to where you want them, also on another screen, or choose
  the place, how long they stay and whether they show over full-screen games under **More options**.
- The **Windows banners** switch is now **Phone notifications** in Settings, and **Pop-ups** on the
  Notifications page.
- **The call card** has **Decline with a message** with three ready answers. A missed call stays until
  you close it.

## 2.23.0 - 2026-12-24

### Added

- **Phone apps in their own windows.** The new **Apps** tab on the PC lists the phone's apps. Opening
  one shows it in its own window on a separate display, while the phone's screen stays free.
- **Pin the apps you use.** Pinned apps come first, then the ones you opened lately, and `Ctrl+K`
  finds any app by name.
- Apps need Android 11 or later, the hands-free extras and the same Wi-Fi. They can be switched off
  like the other features.
- **Talk to any agent that runs in Lattice.** While Lattice is open on the PC, the phone can message
  Codex and Antigravity as well as Claude Code, stop a turn, and show the session on the PC. New and
  continued sessions open in Lattice instead of a separate terminal window. It needs Lattice 0.7.0 or
  later, with its **Slate and Duet** mod on.
- **Antigravity in New agent,** and your plan limits on the Agents page, both through Lattice.
- **Stagehand's shortcuts.** While Stagehand runs on the PC, **Lights**, **Screens** and **Everything
  off** are on the phone's Home and in `Ctrl+K`. **Everything off** is also a widget action and a
  Quick Settings tile.
- **Recent text** on the PC's Phone page keeps the last 10 texts that went between the devices, to
  copy one again. It is not saved, and private text never appears in it.

### Changed

- **A new Home on the PC.** Six tiles show the phone's screen, play its sound, turn on its camera, find
  it, quiet it and send the clipboard. Below them are what's new, the latest photos and the files, and
  what the phone is playing. One menu on the left replaces the tabs and the list of controls.
- **A new Home on the phone.** The PC's screen, four buttons (files, clipboard, ring and lock),
  Stagehand's shortcuts and the PC's media fit on one page. Below them are the busy agents, the last
  file and the state of the PC. The tabs are now **Home**, **Agents** and **Settings**, and **Sharing**
  is in Settings.
- **Fewer options in sight.** Settings show what most people change. The rest waits under **More
  options** or **Details**, on both devices, and works as before.
- **Pop-ups on the PC** have three choices: **Off**, **Important** (messages, calls and your phone ringing
  this PC) and **All**. Each kind can still be chosen under **More options**.
- **A new Agents page.** Answers have headings, lists, tables and code blocks, drawn with code from
  [Slate](https://github.com/Project-Graphite/slate). Agents that need you come first, then those at
  work, then the earlier ones. The model, branch, tasks and steps of a session are behind its info button.
- The Agents page is always there while **Agents on your phone** is on at the PC, and one switch,
  **Notify me about agents**, replaces three.
- **New agent** offers projects instead of the folders inside them.

### Fixed

- A message sent to an agent from Beacon was missing from the conversation on the phone.
- **The phone could not open the PC's screen while the displays were off,** for example after
  Stagehand's Everything off (`Ctrl+Alt+O`). Duet now wakes them and keeps them on while the phone
  looks. With Stagehand 0.11.0 or later, the lights stay off meanwhile.
- A message to an agent could be marked as failed although it arrived, and **Try again** then sent it
  twice.
- A reply to an agent from its notification kept spinning when the PC was away. It now says that it
  will be sent when the PC is back.
- Tapping an agent's notification showed **Not available** when the Agents page was off.
- **Connect** on the phone's widget and tile did nothing after a disconnect when **Stay available** was
  off.
- Calls from a hidden number did not show on the PC.
- A notification reply, or a call from the PC, that could not reach the phone was lost without a word.
  Duet now says so and keeps the text.
- The phone listed a file as sent before the PC had all of it.
- A phone removed while the relay was out of reach stayed registered there.
- The PC's log filled with the same connection error while the phone was away.

## 2.22.1 - 2026-12-24

### Added

- **The PC tab on the phone shows what the PC is playing,** with its title, artist and cover above the
  media buttons.
- **The agents are on the PC tab.** While the Agents page is on, a card lists up to four agents and
  what each one is doing. A tap opens the agent.
- **Meters for the PC's CPU, memory, drive and battery.** One turns amber when it needs attention.
- **Pictures of the PC's displays on the PC tab.** Turn on **Show small pictures of the displays on the
  phone** under **Screens** on the PC. It is off by default, because the PC shows no notice while the
  phone looks at these pictures. On mobile data they refresh once a minute.

### Changed

- An agent's waiting question is now the first thing on the PC tab.
- The drawing of the displays takes less room while their pictures are off.
- Version 2.22.0 was never published, because its Android build failed. This version has its changes.

### Fixed

- Duet for Android could close by itself when its notification access was turned off.
- Duet for Android could close by itself when Android refused to let it start after a restart or an
  update. It now shows a notification that opens it.

## 2.21.0 - 2026-12-24

### Changed

- **The left side of the PC window is for controls.** Show the phone's screen, play its sound, turn
  on its camera, ring it or turn on Do Not Disturb with one click. Each row says what a click does and
  shows its state while it is on, and its arrow opens the page.
- What the phone is playing stays at the bottom left with its buttons, on every page.
- The lists and pages have more room, because the left side is narrower.
- **Mobile data** shows beside the battery while the phone isn't on Wi-Fi.
- The quick buttons on Home show only in narrow windows, where the left side is a strip of icons.

### Removed

- The drawing of the phone with its clock and wallpaper colours. The phone no longer sends its
  wallpaper colours to the PC.

## 2.20.0 - 2026-12-23

### Added

- **A new Duet for Android with two main tabs.** **PC** has everything for using the PC from the
  phone, and **Sharing** has everything the PC can use from the phone.
- **The PC's displays, drawn as they stand on the desk.** Tap one to see and control it.
- **Connection details:** tap the PC's name to see which ways to the PC work right now, and change
  Away mode, mobile data and **Save mobile data** there.
- **A switch for each feature** on the Sharing tab. A row opens the feature's state, buttons and
  settings.
- An agent's waiting question, the last files and the PC's media buttons are on the PC tab.

### Changed

- Settings opens from the top right of the PC tab, and Files from its card there.
- On tablets and unfolded phones both tabs use two columns.
- Whether the PC is in use, idle or locked is one line, and a tap shows the PC's details.

### Removed

- The Home tab with its arrangeable blocks, and the phone media card, which Android already shows.
- **Only selected features** on the phone. The switches on the Sharing tab do the same.

## 2.19.0 - 2026-12-23

### Added

- **A new Duet for Windows:** your phone is on the left, in its own shape and wallpaper colours, with
  its clock, signal, battery, Do Not Disturb and what is playing. Click it to show its screen.
- **One list on Home:** texts, calls and notifications together, newest first. Read, reply, call back
  or dismiss without leaving Home. The newest unread text opens ready for a reply.
- **Beside the list:** the latest photos, file transfers with their progress, and the last thing
  copied on either device. Drop files anywhere in the window to send them.
- **Screen, Sound, Camera and Ring** start with one click under the phone.

### Changed

- Messages, Calls, Notifications, Photos and Files are tabs at the top, and pages use the full height
  of the window. The settings of the screen, sound, camera and phone open from the dots under each
  button.
- The window adapts from small to very large displays: the phone folds into a strip of icons when
  there is little room, and grows with the photos when there is a lot.
- Rows, pages and the phone move smoothly when something changes, and stay still when Windows'
  animation effects are off.

### Removed

- Arranging, resizing and hiding the cards on Home. The list replaces the cards.

### Fixed

- The Phone page no longer opens with "Your phone is ringing this PC" while nothing rings.

## 2.18.0 - 2026-12-23

### Added

- **Away mode through a relay:** the phone reaches the PC from any network, without a public address
  or an open port on the router. Open an invite link on the PC and choose **Join**; the paired phone
  joins by itself. The relay can't read what passes through it.
- **Run your own relay:** a small server in `relay/`, started with Docker, that only people you
  invite can use. Create invites, see how much each person used and remove people under Settings,
  **Use Duet anywhere**. Each invite works once, for one day.
- **Connect directly too** chooses whether Away mode also opens a port on the router. It is off when
  joining a relay switches Away mode on.

### Changed

- Away mode, the relay and the custom address are together under **Use Duet anywhere** in the PC's
  settings.

### Fixed

- **Phone screen:** the picture and control from the PC start together, in about two seconds.
  Sometimes the screen took over ten seconds to appear and then couldn't be controlled. Stopping the
  screen and showing it again right away works too.
- **Away mode:** switching Wi-Fi off on the phone no longer ends what is running. The PC waits for
  the next network, as it already did when Wi-Fi went out of reach.
- **Agents:** Duet says when Beacon needs a newer Duet, tells a closed Beacon from one that isn't
  installed, and no longer shows sessions from a Beacon that is gone.

## 2.17.0 - 2026-12-23

### Added

- **Away mode:** Duet stays connected when the phone moves between Wi-Fi and mobile data. The phone
  screen, the camera, the PC screen and PC sound continue after a short pause, file transfers
  continue where they stopped, and nothing sent during the switch is lost. Needs this version on
  both devices.
- **Save mobile data**, on the phone under Settings, **Connection**, on by default. On mobile data,
  video is smaller and less smooth, the devices check in less often, and copied images, album art
  and app icons aren't sent by themselves. The setting shows how much mobile data Duet used this
  month.

### Fixed

- **Notifications:** after a new connection, the PC's list matches the phone's. Notifications
  dismissed or received while the devices were apart are no longer wrong or missing.
- **Phone audio:** a short stall on a busy phone no longer stops the sound for good.

## 2.16.0 - 2026-12-23

### Added

- **Agents:** opening a Claude Code or Codex session on the phone shows the whole conversation, with
  the steps between messages folded into one line. Scroll up to load what came before.
- **Agents:** a message can continue a session that Beacon can't wake, Codex included. The PC opens
  it in a new terminal window.
- **Agents:** **New agent** starts Claude Code or Codex on the PC from the phone, in a folder your
  sessions used lately.
- **Agents:** **Notify me when an agent finishes or stops** says when a turn ends, fails or gets
  stuck, with **Reply** in the notification. It starts with the same choice as **Notify me when an
  agent needs me**. A question with up to three answers can be answered from its notification.

### Changed

- **Agents:** a message written while the PC isn't connected waits on the phone and is sent when the
  PC connects. A message that fails stays in the conversation with the reason and **Try again**.
- **Agents:** the last sessions and conversations stay readable while the PC isn't connected.
- The PC sends agent updates only while the Agents page is on screen or a notification needs them.

## 2.15.5 - 2026-12-23

### Added

- **Files** on the PC: `Enter` opens the selection, `F2` renames it and `Delete` moves it to the
  recycle folder.

### Fixed

On the PC:

- **Calls:** clicking a row in the history only selects it. Its call button, or `Enter`, calls.
- **Messages:** a text reply that couldn't be sent waits in the conversation, and Duet says why it
  wasn't sent.
- **Files:** when one file can't be sent, the others still go, and Duet names the ones left out.
  Folders are named too, because Duet sends files only.
- **Notifications:** **Clear all** also clears the notifications on the phone.
- The window no longer freezes while another app holds the clipboard or while remote desktop
  starts.
- With pop-ups off, Duet opens when the phone needs a tap to share its screen or sound.
- **Ring phone** says when the phone couldn't ring.
- Shortcuts are only taken from other apps for the parts of Duet you use.
- Duet uses less processor time in the background and while the phone views a PC screen that isn't
  changing.
- Uninstalling removes Duet's start-up and **Send to** entries for every Windows account.

On the phone:

- **Stay available** off: Duet stays connected until a transfer, a stream or a file pick finishes.
- **Ring phone** works on Android 17 while Duet is in the background, and the phone reports when it
  can't ring or can't silence a call.
- **Agents:** a request stays on the phone until the PC confirms your answer, and says why if the
  answer didn't go through. Agents shows in the phone's settings only when the PC offers it.
- The PC screen resumes when you come back to it, and copying a large picture no longer freezes the
  app.
- **Do Not Disturb** on the PC shows the phone's real state.
- The phone says when locking it stopped screen or sound sharing.
- Files show as sent only once the PC has them, and files that can't be read are named.
- Phone media asks for notification access itself, home screen widgets stay current, and launcher
  shortcuts wait for the connection.
- **Lock Duet** hides the app's preview in Recents on Android 13 and later.
- Switches and segmented choices move the right way in Arabic.

## 2.15.4 - 2026-12-13

### Removed

- The **Phone** page in Duet for Windows no longer has the **Find & lock** section. Its only row,
  **Lock this PC when I walk away**, opened the Dynamic lock setting in Windows. The line that
  section showed while the phone rang is gone with it; the page's button still reads **Stop
  ringing**. **Ring phone** and the phone's **Lock PC** work as before.

## 2.15.3 - 2026-12-13

### Changed

- **Beacon extension:** the phone no longer notifies you about an agent's request while you are
  looking at that agent's session on the PC. The notification arrives when you switch to another
  window, lock the PC or leave it idle, if the request is still waiting. This needs a Beacon newer
  than 0.2.2, which reports the sessions in view. With an older Beacon, notifications work as
  before.

## 2.15.2 - 2026-12-10

### Fixed

- Duet for Android 2.15.0 and 2.15.1 closed as soon as it started, so the PC could not connect to
  the phone. The widgets added in 2.15.0 brought in a background-task library whose database the
  release build could no longer create. Duet for Android starts again.

## 2.15.1 - 2026-12-09

### Fixed

- Duet for Windows no longer closes when GitHub refuses an update check, for example after too
  many checks in an hour. **About and updates** shows the reason and Duet tries again later.
- Duet for Windows no longer closes when Windows can't say whether Duet may show notifications.
  The notification shows inside Duet instead.

## 2.15.0 - 2026-12-09

### Added

- **Calls:** an incoming call shows a card on the PC that stays until the call is answered,
  declined or missed. It shows the caller's photo, name and number, with **Decline**, **Answer on
  phone**, **Silence ringer** and **Reply with a message**. A missed call stays on the card with
  **Call back** and **Message**. Silence needs Do Not Disturb access on the phone.
- **Notifications:** **Quiet hours** and **Mute by keyword** on the phone's Notifications screen
  keep matching notifications off the PC.
- **Global shortcuts** under Settings → This PC: show the phone screen, play phone audio, play or
  pause phone media, send the clipboard, ring the phone, take a screenshot and start or stop a
  recording, from anywhere in Windows. Click a shortcut to change it.
- **Screenshots and recordings** of the phone screen: F12 and Shift+F12 in the phone screen
  window, the new **Capture** panel, or the tray menu. Screenshots go to `Pictures\Duet` and the
  clipboard, recordings to `Videos\Duet`. With scrcpy, only recording works.
- **Send to phone** from File Explorer's **Send to** menu. The installer can also add **Send to
  phone with Duet** to the right-click menu.
- **Android widgets:** PC media controls, quick actions and connection status.
- **Quick Settings tiles:** PC screen, Send clipboard, Ring PC and PC connection.
- **Direct Share:** each paired PC shows in Android's share sheet.
- **Use Away on mobile data** in the phone's Settings. Turn it off to keep Away off mobile data.
- **Arabic** on Android. Pick it in Android's per-app language settings; the layout mirrors.
- **Copy diagnostics** on the Pair page and in Settings → About.
- Home suggests **Set up hands-free** when the phone still needs USB setup, and the phone suggests
  adding a tile or widget.

### Changed

- Duet for Windows animates page changes, the rail selection, menus, progress, loading
  placeholders and buttons. It follows the Windows animation setting.
- Icon-only buttons on Android are labelled for TalkBack.
- Duet for Android starts faster.

### Fixed

- Duet for Windows no longer reports an error while it quits.

## 2.14.0 - 2026-12-09

### Changed

- **Battery:** both apps do less while nothing is open. The PC looks for an absent phone less
  often after the first 2 minutes. On Wi-Fi with nothing streaming, both devices check the link
  every 20 seconds instead of every 5. The phone keeps its screen at the fastest refresh rate only
  in **PC screen**. A phone or PC still on an older Duet keeps working.
- **Away** waits up to 15 minutes between retries on a metered network.
- Messages, PC screen and sound use less CPU on both devices.
- **Animation effects** on Windows take effect without restarting Duet.
- **Android:** back gestures show a preview of where they go. Duet follows the system theme unless
  you chose one.

### Fixed

- Duet for Windows no longer freezes while it reads a large clipboard image. It restarts by itself
  if it crashes.
- Closing Duet for Windows also closes the **Phone screen** window it opened.
- The phone no longer stalls for a moment when the link to the PC stops.
- TalkBack reads the unread counts on the tabs.

## 2.13.0 - 2026-12-07

### Changed

- **Phone audio** and **PC sound** over Wi-Fi are compressed, so an hour of sound uses about
  60 MB instead of about 700 MB. A phone or PC still on an older Duet keeps working.
- **PC screen** starts at **Saver** quality and **30** frames a second on a new install, which
  uses about a quarter of the data of Balanced at 60. Settings you already chose stay as they are.

### Fixed

- **Phone audio** stops after 5 minutes in which nothing played, instead of sending silence until
  you stop it.
## 2.12.0 - 2026-12-04

### Added

- **PC screen** has a full PC keyboard with function keys, arrows, Home, End, Page Up and Page
  Down. Switch between it and the phone keyboard from either one.
- **Typing** in the PC screen menu: **Live** sends keys as you type, **Preview** also shows what
  you typed, and **Compose** lets you write on the phone and send it all at once.
- **Lock Duet** under Settings asks for your fingerprint or screen lock when you open Duet. It is
  off by default.

### Changed

- **PC screen** no longer asks for your fingerprint or screen lock, and shows in screenshots and
  recent apps.
- The PC screen menu shows Trackpad, Touch, Keyboard and Fit as icons.

### Fixed

- The PC cursor no longer turns faint after a press and hold, and no longer grows when you zoom.
- Gboard voice typing works in PC screen again, and corrected words are fixed on the PC.
- Two-finger scrolling works when a finger lands near the screen edge, and no longer turns into a
  zoom.

## 2.11.0 - 2026-12-03

### Added

- **Only selected features** under Settings on either device. Choose the features to keep, and
  Duet removes every other feature from both apps and switches it off. The choice follows to the
  other device.
- **PC screen** shows all your displays in one picture. Open the session menu to go to a display,
  leave one out with its eye button, or choose **Fit all displays**. Moving between displays no
  longer restarts the picture.

### Changed

- **PC screen** responds faster. The phone shows each frame as soon as it is decoded and no longer
  holds the picture back to match PC sound, and the PC sends frames at a steadier pace.
- **Trackpad** mode keeps the view centred on the cursor, zooms around it, and lets a flick carry
  the cursor on.
- **Touch** mode: drag with one finger to move the view, drag with two to scroll, and press and
  hold before dragging to drag on the PC. A two-finger tap right-clicks. A long press no longer
  does.
- The phone keyboard sends each character to the PC as you type it.

## 2.10.0 - 2026-12-03

### Added

- **Wi-Fi (scrcpy)** plays uncompressed phone audio on the PC without Bluetooth or the Android
  screen-sharing prompt. It needs Android 11 or later and a one-time Hands-free extras setup.
- Android's Duet notification shows the playback level while Wi-Fi forwarding is active. Use
  **Volume −**, **Volume +** and **Stop phone audio**, or tap the notification to open the slider.

## 2.9.1 - 2026-12-03

### Added

- Adjust the volume of phone audio playing on the PC over Wi-Fi from Duet on either device. The
  sliders stay in sync, and changing the level keeps the stream running.

## 2.9.0 - 2026-12-03

### Added

- About on both apps includes the complete release history, available offline. Open a version to
  read its changes.
- The Android **Agents** page supports Beacon sessions from Claude Code, Codex, Antigravity,
  GitHub Copilot and external agents. It puts pending requests first, groups sessions by status,
  and shows task progress and formatted plans and messages.

### Changed

- **PC sound** silences the captured Windows output while it plays on the phone. Duet restores
  the previous mute state when sharing ends and respects manual changes during playback.
- The remote desktop keeps the previous picture on screen while switching displays. When Desktop
  Duplication stalls without a first frame, Windows tries Graphics Capture sooner.
- Android uses low-latency decoding where supported. Pinch zoom and Fit and Fill preserve the
  view's focus, and opening the phone keyboard leaves the desktop in place.

## 2.8.1 - 2026-12-02

### Changed

- Automatic phone audio prefers paired Bluetooth and uses Wi-Fi when Bluetooth is unavailable.
  Existing audio preferences are preserved.
- Both scrcpy modes expose **Keep the phone display dark** on the Windows Screens page.
- Windows groups advanced stream controls under **Stream settings** and puts playback controls
  first on Audio. Android retains tab scroll positions and gives remote-session controls larger
  touch targets.

### Fixed

- Built-in phone mirroring keeps the phone awake during the session, stays connected through
  idle video gaps, and recovers cleanly through rotation and rapid restarts. Cancelling a drag
  releases the pointer, and a stale Android approval prompt cannot approve a newer request.
- PC screen can fall back to Windows Graphics Capture. Android checks the stream size after
  applying quality and Away limits and offers a display picker after a failed attempt.

## 2.8.0 - 2026-12-02

### Changed

- **Duet for Windows has eleven pages instead of eighteen.** Home (was Overview), Screens, Audio,
  Camera, Messages, Calls, Notifications, Photos, Files, Phone and Settings.
  - **Screens** holds the phone's screen and PC screen. One control chooses how the phone's screen
    is shown: Duet, scrcpy (Wi-Fi) or scrcpy (USB), with that method's settings under it. "Show
    phone screen" starts the chosen method from the page, Home, the tray and the search box; USB
    mirroring no longer has its own page or action.
  - **Audio** also holds the phone's media player (was Now playing).
  - **Phone** holds clipboard sync, Do Not Disturb, ring and lock (was Find my device), Hands-free
    extras and the phone's details.
  - **Settings** holds About and updates.
- **Every setting sits on its page.** The gear buttons and settings sheets are gone, and nothing is
  hidden in a folded section except the custom Away address and the legal documents.
- **Notifications** shows its settings beside the feed. "Windows banners" there is the same switch
  as the one under Settings › Pop-ups, and choosing Banner for an app while banners are off offers
  to turn them on.
- **Duet for Android has four tabs: Home, PC, Files, Settings.** Home has six quick actions and a
  Features list (Phone screen, Phone audio, Camera, Clipboard, Notifications, Do Not Disturb, Phone
  data); each row shows its state and opens its action and all its settings. Nothing opens on a
  long press any more. The PC tab holds PC screen, Ring PC, Lock PC, PC media and the PC's
  details. Permissions and Hands-free extras have their own screens under Settings.
- **The PC screen viewer on the phone is rebuilt.** A handle on the left edge opens a drawer with
  the input mode, keyboard, fit, display list (portrait monitors are marked), PC sound, quality,
  gestures and Disconnect. A landscape PC on a portrait phone opens zoomed to a readable size and
  the view follows the pointer; "Fit to screen" shows the whole desktop. Opening the keyboard no
  longer shrinks the picture. The key strip has keycaps that show an armed and a locked modifier.
  Back closes the keyboard, then the drawer, and otherwise opens the drawer; only Disconnect ends
  a session.
- **One word for each thing on both apps:** Show phone screen, Play phone audio, Phone media, PC
  sound, Do Not Disturb (Off, Priority, Alarms, Silent), Pair a phone, Appearance.
- **Calmer controls on both apps:** outlined main buttons on the phone as on Windows, the same
  segmented control, red-tinted Delete and Forget confirmations, one look for empty pages and
  status lines.
- Away no longer blanks a page: only what needs the same network is disabled, with the reason
  beside it.
- Do Not Disturb has a place on Windows (the Phone page, as well as Home) and works on the phone
  whether or not it is connected.

### Added

- The phone can switch "Show phone notifications on PC" itself, and shows whether Photos,
  Messages, Calls and Phone storage are shared (Features › Phone data).
- A PC that is too old for a feature now says "Update Duet on your PC to use this." on the phone.

### Fixed

- **PC screen could not start on a rotated (portrait) monitor.** It ended at once with "The PC
  display is no longer available". Windows reports such a monitor's size already rotated and Duet
  rotated it a second time, so its own check failed.
- Quality choices with the same name in two places on one page could cancel each other.
- Stop ringing disappeared from the phone when the connection dropped while it rang.
- A label could break in the middle of a word in a narrow window at a large Interface size.
- A closed Duet window on the PC kept reacting to events in the background.
- The phone's Home title was cut by the status bar when scrolled.

### Security and privacy

- Nothing a paired phone or PC can do has changed, and no message between the apps has changed.
- The two PC-only switches for PC screen keep their text, their administrator approval and their
  warning, and now sit on the Screens page. Open on PC still asks first, and the viewer still
  needs the phone's screen lock and stays out of screenshots.

## 2.7.0 - 2026-11-30

### Added

- **Interface size** on Windows, under Settings › This PC: 90%, 100%, 110%, 125% or 150%, also with
  Ctrl+Plus, Ctrl+Minus and Ctrl+0. Everything scales, including menus, tooltips and Duet's small
  windows; the phone's screen window and pictures do not.
- **PC media on the phone.** A row on the phone's Home with previous, play or pause, next, volume
  down, mute and volume up for the PC. It works on Wi-Fi, Bluetooth and Away, and shows once the PC
  is on 2.7.
- **Open on PC.** Share a link from any app on the phone to "Open on PC", tap Open in Duet's
  confirmation, and it opens in the PC's default browser. The PC must be unlocked; the phone says
  whether it opened.
- **Expand a preview.** A button in the preview pane, or a double-click on the picture or video,
  makes the preview cover the whole page; Escape goes back.

### Changed

- **Duet for Windows fills the window.** Pages no longer stop at 1280 pixels. Photos and Files use
  the whole width and height, with the preview pane at about 40% of the page; Overview adds
  columns; Settings and the other pages of options flow into two or three columns on a wide window;
  Calls and Notifications use the full height.
- **Duet for Android adapts to the screen.** Home and Settings use two columns in landscape and on
  wide screens, the quick actions add columns, and rows stack instead of breaking words at large
  font sizes and on narrow screens.
- **Updates show what they are doing.** "Check now" on Windows shows the new version and what
  changed before anything is downloaded. "Download and install" shows a progress bar with the size,
  can be cancelled, and starts the install when the download is verified. On the phone the notes
  sit above "Download and install" and the download shows its size. Automatic checks still download
  in the background.
- Duet for Windows reopens where it was: position, size and whether it was maximised.
- A video preview shows its thumbnail until you press Play, instead of a black rectangle.

### Fixed

- After a newer release was found, the PC could offer the phone an older update whose file it had
  already deleted, and the phone's update failed.
- A failed download said "Couldn't check" and left no way to check again.
- The PC status line on the phone's Home was cut off at large font sizes.

### Security and privacy

- A paired phone can now press the PC's media and volume keys, and open web links on the PC while
  it is unlocked. Links must be `http` or `https`; the PC opens nothing else, at most one a second,
  and logs neither links nor keys. There is no switch for either.
- Open on PC asks on the phone first, showing the PC's name and the link's address, so another app
  on the phone cannot open a link on the PC by itself. The PC checks its desktop right before
  opening and refuses when it is locked or cannot tell.
- The updater's checks are unchanged: only GitHub's hosts, the size limit, and the published
  SHA-256 before a file is kept or run.

## 2.6.0 - 2026-11-30

### Added

- **Previews on the PC.** Pictures, video, audio, text and PDF from the phone open in a pane inside
  Files and Photos, with the file's actions beside it, without saving a copy first. Photos now
  lists the phone's videos too. Previews are kept in a cache of up to 2 GB for each phone; Duet
  asks before previewing anything over 300 MB, and forgetting a phone deletes its cache.
- **PC sound on the phone.** While you view the PC's screen, the phone plays what the PC plays, in
  step with the picture: uncompressed on Wi-Fi, AAC away. A Sound switch in the viewer's menu turns
  it off. The PC's speakers are not muted.
- **Lock screen and administrator prompts.** A second PC-only switch under PC screen, "Also at the
  lock screen and administrator prompts", keeps a session going when the PC locks, shows the lock
  screen, sign-in and administrator prompts, and adds Ctrl+Alt+Del on the phone. It is off by
  default, needs one administrator approval, and enables a Windows service that runs with system
  rights. Read the warning under Security and privacy before turning it on.
- **Scrcpy over Wi-Fi** is back as a choice under "Show screen with" on the Screen page. It shows
  and controls the phone without Duet's accessibility service. It needs Hands-free extras; for each
  mirror Duet switches Developer options, USB debugging and wireless debugging on and puts all
  three back as they were afterwards, also after a lost connection or a restart.
- **PC status on the phone's Home:** locked or in use, time idle, processor, memory and free disk
  space, updated as they change.

### Changed

- **Away mode is a direct connection, and the relay is gone.** The phone now connects straight to
  your PC over the internet, with no relay or other service in between. Duet for Windows listens on
  TCP port 47824 and asks the router through UPnP to forward one port; forward it yourself if the
  router does not. Almost everything works away now, including audio, the phone's screen, the
  camera, files, photos and previews; only pairing, Hands-free setup, USB mirroring, scrcpy over
  Wi-Fi and handing the phone its update need the same network. Video away is capped at 1280
  pixels, 30 frames a second and 3 Mbit/s. Only the PC can switch Away mode on, it needs "Connect
  over" on Auto, and it needs a public address that stays the same while you are away. The `relay`
  folder and the relay address setting are removed.
- **The PC screen viewer follows Chrome Remote Desktop.** Trackpad mode (move the pointer like a
  touchpad, drawn on the phone) and Touch mode (tap where you touch), two-finger scroll, pinch to
  zoom, a key strip with modifiers that can be armed or locked, more keys, middle click, and one
  session menu for input mode, keyboard, display, zoom, quality, Sound, Ctrl+Alt+Del and
  Disconnect. A dropped connection resumes by itself for up to 30 seconds without asking for the
  screen lock again.
- **Private clipboard clips are sent.** A clip an app marks private, such as a password copied from
  a password manager, now follows the same Clipboard sync rules as any other clip instead of being
  refused with "Not sent: marked private". The mark travels with it: the receiving PC keeps it out
  of clipboard history and cloud clipboard, and the receiving phone marks it sensitive.
- The phone's Home no longer shows Duet's version; it is on the About page.
- Files and Photos on the PC keep their actions in the preview pane, and Settings shows the Away
  details only while Away mode is on.

### Fixed

- Wireless debugging that Duet 1.0 or 1.1 left switched on is switched off once after the update.
- The PC screen session no longer restarts when the phone changes between light and dark theme.

### Security and privacy

- **The lock screen option gives a path to administrator rights.** While "Also at the lock screen
  and administrator prompts" is on, another program running under your Windows account, or anyone
  who controls your paired phone, could use Duet to get administrator rights on the PC. Turn it on
  only on a PC you trust. The service accepts only the installed Duet of the person signed in at
  the PC, over local pipes; on the lock screen and administrator prompts it shows a notice that the
  phone is viewing, and sends no picture and takes no input when it cannot show it.
- **Away mode opens a port on your router while it is on.** A connection must prove it holds the
  pairing secret, with a time and a one-use number, before the PC answers at all; the usual pinned,
  end-to-end encrypted connection follows. The phone can turn Away mode off but never on. Duet
  removes the forward it made when Away mode is switched off, when it exits and when it next
  starts.
- Setup adds the Windows Firewall rule "Duet Away" for TCP port 47824 and installs the `DuetHost`
  service disabled. Uninstalling removes both and puts Windows' Ctrl+Alt+Del policy back.
- With PC to phone clipboard sync on, passwords copied on the PC now reach the phone. Choose a
  Clipboard sync mode without that direction if you do not want that.
- The privacy policy, terms and security policy cover direct Away mode, the service, PC sound,
  previews, scrcpy over Wi-Fi and private clips.

## 2.5.0 - 2026-11-30

### Added

- **PC screen on the phone.** See and control the PC from the phone with touch and a keyboard:
  tap, long press for right-click, drag, two-finger scroll, pinch to zoom, a key strip and a monitor
  chooser. It is off until you switch on "Allow this phone to view and control this PC" on the PC.
  The phone asks for its screen lock or fingerprint before every session, and the PC shows a small
  "is viewing this PC" window with Stop. It stops when the PC locks or sleeps, and works only while
  the PC is unlocked.
- **Away mode.** Stay linked over the internet when the phone and PC are on different networks,
  through a relay you run yourself from the new `relay` folder (it fits Cloudflare's free plan).
  The connection stays end-to-end encrypted, so the relay cannot read it. Clipboard text,
  notifications, text messages, calls, now playing, Do Not Disturb, ring, lock PC, phone status,
  Claude agents and PC screen at lower quality work away. Audio, the phone's screen, camera, files,
  photos and updates say "Needs the same network". Off by default.
- **Safe for banking apps.** On by default on the phone. Duet's accessibility service now stays off
  unless the PC is controlling the phone at that moment, so apps that refuse to open while an
  accessibility service is on, such as InstaPay, are not blocked by Duet. While it is on, phone to
  PC clipboard is manual and controlling the phone from the PC needs Hands-free extras. The setting
  also offers to turn off USB debugging.
- **Copy to PC** in the phone's text selection menu: select text in most apps and send it straight
  to the PC's clipboard. It needs no accessibility service.

### Changed

- **Screens reworked on both apps.** On Windows: the Overview is one row of actions with the rest
  under More, plus Status, Messages, Calls and Photos; the empty "Ready" cards are gone; Settings is
  grouped into This PC, Paired phone and Away; Hands-free extras is one list of steps; Messages,
  Files and Photos fill the window. On the phone: the PC's name is a normal header instead of a
  giant title; unpaired Home shows the pairing steps; Settings is grouped into General, Connection,
  Permissions and Banking apps with one row style; "Finish setting up" is one row per item.
- **Phone to PC clipboard notices more copies** when Safe for banking apps is off: any button whose
  label contains Copy or Cut, and apps that confirm a copy with a short pop-up message, as Samsung
  phones do.
- The same words for the same things on both apps: Show screen, Play audio, Camera, Send files,
  Send clipboard.

### Fixed

- The phone no longer keeps its accessibility service on while idle when Hands-free extras are set
  up and clipboard sync includes Phone to PC. Turn Safe for banking apps off to get that back.
- A replaced connection could keep controlling the phone after the PC reconnected.
- "5 things to finish" could open a list of four, and Settings could show a missing permission as
  allowed.
- The phone could not stop its connection attempts while waiting for the PC.
- The PC kept looking for a phone that had forgotten it; the phone now tells the PC.
- A loading placeholder in the Messages widget overflowed at 150% scaling.

### Security and privacy

- The PC screen permission lives on the PC only and the phone cannot change it. Input is accepted
  only from the live session, inside the chosen monitor, from a fixed list of keys, and every held
  button and key is released when a session ends.
- The relay address can be set only on the PC. Pairing is never possible through a relay, and a
  relay sees only encrypted bytes, the two IP addresses and a room name that identifies nobody.
- The privacy policy, terms and security policy cover Away mode, PC screen and Safe for banking
  apps.

## 2.0.2 - 2026-11-29

### Changed

- **Motion on both apps:** page and tab transitions, hover and press feedback, sections that open
  smoothly, sliding switches and choices, and status changes that fade. Each app follows its
  system's animation setting.
- **On Windows:** outlined main buttons, page titles and content aligned on every page, Settings
  controls in one column, one state line per view, an even quick-actions grid, a list-style Calls
  widget and a centred dial pad.
- **On the phone:** one "things to finish" row instead of stacked permission cards, equal-height
  widgets side by side, one status line on feature pages, a clear selected option, disabled
  switches that say why, the PC tab kept while paired, and a compact header in landscape.

## 2.0.1 - 2026-11-28

### Changed

- **The monochrome Graphite look is back** on both apps: ink on paper, colour only for status.
  Dark is the default; Light and System stay available under Appearance.
- **A cleaner layout everywhere.** Nothing overlaps or gets cut off at any window size, scaling or
  text size; repeated labels, extra buttons and decorative borders are gone; every view and widget
  shares one frame with one main action, and rarely used options sit behind More.
- **Dashboards that fit their content:** empty widgets shrink to one line, widgets pack without
  gaps, and loading placeholders give way to what the phone has reported.
- **On Windows:** a Ctrl+K command palette, keyboard shortcuts shown in tooltips, and Messages,
  Calls and Files that show one pane at a time in a narrow window.
- **On the phone:** a side rail and side-by-side views on landscape, tablets and foldables, titles
  that collapse as you scroll, predictive back, and one compact "things to finish" row.

### Fixed

- The menu on Windows can be collapsed again, by its button and in narrow windows.

## 2.0.0 - 2026-11-28

### Added

- **Phone Link's features, on our own design.** Messages (SMS and MMS pictures), Calls (dialer,
  contacts, history, answer and decline), Photos (with a new-screenshot alert and Snipping Tool),
  Now playing, notification actions, replies, dismiss and per-app filters, Do Not Disturb, phone
  status, the phone's storage, picture clipboard both ways, and dropping files on the phone's screen
  window.
- A dashboard of widgets you arrange and resize, a collapsible menu, quick actions in the tray and the
  taskbar jump list, light and dark themes, and Mica on Windows 11.
- The phone app's own new design: the PC at the top, one set of quick actions, live widgets, a view
  per feature and permissions asked per feature.
- The phone's notification button plays audio by default and can be set to show the screen, send
  the clipboard, ring the PC or nothing.

### Changed

- Duet's own design system on both apps, shared from one token file; nothing of Graphite remains.
- No pop-ups by default on either device: each kind has its own switch under Settings, Pop-ups.

### Security and privacy

- Disconnect on the phone now stops every connection, including files, photos and storage.
- The phone dials and texts only plain numbers: no service codes, no emergency numbers, at most ten
  recipients and thirty texts a minute.
- Duet for Windows never runs a program from the phone, shows the same file name it saves, and marks
  files from the phone as downloaded.
- Oversized images, lines and downloads are refused instead of exhausting memory or dropping the
  link; cached photos and pictures are kept per phone and removed when you forget it.

## 1.5.0 - 2026-11-27

### Changed

- **Clipboard sync has four modes:** Off, PC to phone, Phone to PC and Both ways (the default),
  chosen on either app. What you send on purpose, such as Send clipboard now, still goes across in
  every mode. An existing "Keep both clipboards in sync" setting becomes Both ways, or Off.
- **Phone to PC by itself:** while the mode includes Phone to PC, the phone notices a copy from a
  text field's Copy or Cut button or Android's "copied" pop-up and sends it at once. This keeps
  Duet control on in Accessibility; with Hands-free extras Duet switches it with the mode. Copies
  made another way go across when you open Duet or tap Send clipboard. Sensitive clips are never
  sent.

## 1.4.2 - 2026-11-27

### Fixed

- The phone's update no longer fails with "No answer from your PC" when Duet for Windows has just
  restarted after its own update. The PC now checks at once when the phone asks or connects.

## 1.4.1 - 2026-11-27

### Changed

- **Phone app:** one choice control everywhere (a segmented row, or a sheet with options when they
  don't fit), proper expandable sections, one subtle tap highlight shaped to what you tap, visible
  "off" switches, consistent buttons, and layouts that hold at the largest text size.
- **Windows app:** hover and pressed states on every control, a dark tray menu and ring window,
  "Forget this phone" confirmed in place, a window that fits the screen at high scaling, a shorter
  mirror window title, and release notes folded away in About.

### Fixed

- The Windows updater no longer stops on an unexpected answer from the network, holds the checked
  setup file until it runs, refuses a redirected updates folder, and restarts Duet if a silent
  update fails.
- Received files with reserved Windows names or hidden text-direction characters are saved safely.
- Duet for Windows no longer stops on a full disk, a network switch, an edited settings file or an
  odd value from the phone, and keeps logging when the old log is locked.
- "Start Duet when I sign in" survives the move from the old per-user install.

## 1.4.0 - 2026-11-27

### Added

- **Built-in updates.** Duet for Windows checks GitHub, downloads the next release, verifies it and
  installs it with **Install and restart** (one Windows prompt). It hands the phone app to the
  phone over the link, so neither needs a trip to the releases page. "Check for updates
  automatically" in Settings turns the checks off. Hands-free extras can also let the phone install
  updates without a settings trip.

## 1.3.1 - 2026-11-27

### Changed

- **A new Claude agents screen on the phone.** What needs you comes first, then one compact row
  per session with its state, project, branch and last message. Requests show the command with
  Allow and Deny on one row (Deny and stop sits behind a menu and asks first), questions show their
  answers as buttons, and plans open in full for Approve or Reject. Tap a session for its last
  message, its steps and a reply box. One notification per request, and the home screen shows how
  many need you.
- Duet for Windows now passes each session's branch and last activity time, and when each request
  was made, so the phone can show them.

## 1.3.0 - 2026-11-27

### Added

- **Clipboard sync.** Text you copy on the PC appears on the phone at once. Phone to PC, the
  clipboard goes across when you open Duet, tap Send clipboard (notification, app or shortcut),
  share text to Duet, or copy while you control the phone from the PC; Android does not let apps
  read the clipboard in the background. Text that password managers mark as private, and clips
  Android marks as sensitive, are never sent. On by default; one switch on either device.
- **Shared settings.** Audio route, camera options, screen options, clipboard sync, notifications
  and "Stop when the PC locks or sleeps" show the same on both apps, and a change on one device
  shows on the other at once.
- **Find my device, both ways.** Ring the PC from the phone (an alarm and a Stop window, for up to a
  minute) and lock the PC from the phone, next to ringing the phone from the PC.
- **Device information.** A Phone page on the PC and a PC page on the phone show the other device's
  battery, storage, memory, display, network and versions.
- **Screen up to 120 fps.** Smoothness (Auto, 30, 60, 90, 120), Sharpness (1280, 1920, 2560,
  Native) and Quality settings. Auto follows the PC's monitor, and the phone never goes above its
  own display.
- **Camera controls.** Orientation (Auto, Landscape, Portrait), Quality and 60 fps where the phone's
  camera offers it. The Duet camera now offers 30 and 60 fps to apps.
- **Copy, cut and paste** from the mirror window (Ctrl+C, Ctrl+X, Ctrl+V); paste first sends the
  PC's clipboard to the phone.
- **Beacon extension.** See and answer the Claude agents running on the PC from the phone. Off by
  default, switched on at the PC under Settings, Extensions.
- **More ways to start on the phone:** a Show screen quick-settings tile, app shortcuts for screen,
  audio and clipboard, and sending files from the app.
- **New installer.** Shows the licence and the privacy policy and terms, lets you choose to start
  with Windows, add a desktop shortcut and offer the phone as a camera, and ends with a QR code to
  get the phone app.
- **About pages** on both apps with the version, licence, privacy policy, terms and open-source
  licences.
- **Legal documents:** privacy policy, terms of use, security policy, contributing guide and
  complete third-party notices with their licence texts, shipped in both apps.

### Changed

- **The phone is silent by default** while the PC plays its audio, and its volume comes back when
  the audio stops.
- **Honest connection states.** Both apps say exactly where the link stands: Not paired, Pairing,
  Connected over Wi-Fi or Bluetooth, Disconnected (and on which side), Couldn't connect (and why),
  Reconnecting, Connecting, Waiting for your PC, Stopped.
- Both apps list the features in the same order with the same words, and the descriptions are
  shorter.
- The phone now drops a silent session after 15 seconds, like the PC.

### Fixed

- A phone whose Duet app was reinstalled is recognised: the PC says so and offers to pair again
  instead of looking for the old phone forever.
- A click in the mirror window while control is off now says how to turn control on.
- Many smaller fixes from code review.

### Security and privacy

- The phone asks once, on a "Before you share" page, before it first shares its screen, sound or
  camera.
- The PC's log no longer holds file names or full error messages: it records the operation, the
  address, error codes, the phone's name and device serial numbers cut to their last four
  characters.

## 1.2.0 - 2026-11-27

### Added

- The phone as a webcam for any app on Windows 11.
- Native screen and audio streaming over Wi-Fi, without Developer options.
- Control the phone from the mirror window with mouse and keyboard, through Duet's accessibility
  service.
- Hands-free extras: an optional one-time setup over USB that removes the prompts on the phone.

### Changed

- New interface on both apps.
- The installer installs for everyone on the PC.
- Each app is built from separate feature modules.

### Removed

- Wireless debugging is no longer used. USB mirroring with scrcpy stays for phones with USB
  debugging.

## 1.1.0 - 2026-11-26

### Added

- Connect and play the phone's audio over Bluetooth when Wi-Fi is not shared.

### Changed

- The pairing code can no longer be forced by either device.
- Fixes from a security review.

## 1.0.3 - 2026-11-22

### Changed

- Lower latency: full frame rate, lower audio delay, Wi-Fi locks and USB streaming.

## 1.0.2 - 2026-11-22

### Fixed

- Asks for the local network permission on Android 17.

## 1.0.1 - 2026-11-22

### Added

- An installer for Windows, disconnect from either side, and a guided streaming setup.

### Changed

- New look.

## 1.0.0 - 2026-11-22

- First release: the phone's audio, screen, notifications and files on the PC.
