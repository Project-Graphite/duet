# Mods

Mods extend Duet with buttons, widgets, pages and notifications on your phone. Mods run on your PC. Duet includes no mods by default, and none run until you enable them.

- [Add a mod](#add-a-mod)
- [What the phone shows](#what-the-phone-shows)
- [Write a mod](#write-a-mod)
- [What Duet has for mods](#what-duet-has-for-mods)
- [Mods made for Duet 3.0](#mods-made-for-duet-30)

## Add a mod

Open **Mods** in the left menu of Duet on your PC. **Installed** shows your installed mods, and **To add** lists available mods from the [Project Graphite catalogue](https://github.com/Project-Graphite/modules/blob/main/mods/catalogue.json).

1. Choose **Add** on a mod. Duet downloads it and opens its page.
2. Read **What it may do**. It says whether the mod runs a program, what it sees, what it can do and which passwords or keys it asks for.
3. Choose **Switch on**.

A mod that runs a program has all the rights of your Windows account. Add one only when you trust who made it.

### Add from GitHub

**Add from GitHub** accepts a repository URL such as `github.com/owner/repository`. Duet inspects the latest release and shows its details before installing anything. Third-party mods added from GitHub are not reviewed by Project Graphite.

### On its page

| Part | What it is for |
| :--- | :--- |
| The top | Current status, including anything missing or any errors, along with **Update**, **Try again** and **Switch off** when applicable |
| **What it brings** | Its widgets, pages and buttons |
| **Settings** | Configuration options for the mod. Passwords and keys are stored in Windows Credential Manager and are not shown again |
| **Where it comes from** | Source repository or folder, version, author and the **Remove** button |

- **Updates** are never installed automatically. When an update is available, the mod's card shows an **Update** button. If a new version requests additional permissions, Duet disables the mod until you re-enable it.
- **Remove** disables and deletes the mod, unless another Graphite app has it enabled. Its settings and saved data are kept unless you select **Delete its settings and what it saved too**. Manually installed mod folders are never deleted.
- Other Graphite apps that support mods share this folder. A mod installed in one app is available in the others with the same settings, and is enabled per app.

## What the phone shows

- **Buttons** appear on the phone's Home while the mod is active, and in `Ctrl+K` search on the PC. One button can also be assigned to a home-screen widget action and a Quick Settings tile.
- **Pages** appear as tabs beside Home and Settings (up to two); additional pages open from Home. On screens at least 720 dp wide, list and detail views appear side by side.
- **Widgets** appear on Home. Pending prompts from mods appear at the top.
- **Notifications** include the mod's action buttons and inline reply where supported. Notifications are suppressed for items already open on the phone's screen. Once a mod has sent a notification, you can mute it under **Notify me about** in the phone's Settings.
- **While disconnected**, the phone displays the last cached content and labels it as offline. Queued messages (such as messages to a coding agent) wait on the phone and send automatically when the PC reconnects. Tap **Discard** to cancel a queued message before it sends.

Duet for Android 3.0 and earlier displays buttons only, which the mod's page notes when connected to an older phone app.

A mod can mark a notification as away-only. Duet holds it while the PC is unlocked and active (used within the last 2 minutes), and dismisses it from the phone when you return to the PC.

The phone can't add a mod or switch one on.

## Write a mod

A mod is a folder containing a `mod.json` manifest. It either bundles a program that communicates over stdio, or connects to an existing local PC app over HTTP. The same mod works across all Graphite apps that support mods.

- [Write a mod](https://github.com/Project-Graphite/modules/blob/main/mods/README.md#write-a-mod) starts with a minimal example and includes the validation and test command.
- [The standard](https://github.com/Project-Graphite/modules/blob/main/mods/docs/standard.md) documents every field, message and limit.

To test your mod locally, place its folder in `%LOCALAPPDATA%\Graphite\mods`. The folder name is its ID (lowercase letters, digits and hyphens). Duet detects it immediately as disabled. Whenever any file in the folder changes, Duet disables the mod until you re-enable it so active mods cannot change unnoticed.

To let others add it, publish a release with the zip on GitHub. They add it with **Add from GitHub**.

This `mod.json` connects a lamp that a program on the PC controls:

```json
{
  "name": "Desk lamp",
  "about": "Switches the lamp on your desk",
  "icon": "bulb",
  "address": "http://localhost:5000",
  "state": "state",
  "press": "press",
  "keys": [{ "id": "lamp", "title": "Lamp", "icon": "bulb", "on": "Lamp", "tile": true }]
}
```

`GET /state` answers `{"Lamp": true}`. `POST /press` gets `lamp` as plain text and answers `{"Say": "The lamp is on"}` or `{"Error": "The lamp did not answer"}`.

## What Duet has for mods

A mod declares its required permissions in `reads` and `does`. Duet displays each permission in plain text before you enable the mod.

### Topics

| Topic | Value |
| :--- | :--- |
| `phone` | `{"name", "connected", "over", "battery", "charging"}`. `over` is `wifi`, `bluetooth` or `away`, or `null` when disconnected |
| `media` | What is playing on the phone: `{"app", "title", "artist", "album", "playing"}`, or `null` |
| `pc-screen` | `{"viewing": true}` while the phone is viewing the PC's screen |

Updates are pushed whenever a value changes. Duet does not poll the phone extra times for mods.

### Acts

| Act | With | What happens |
| :--- | :--- | :--- |
| `open` | `link`: `https://`, or `http://localhost:` or `http://127.0.0.1:` with a port | Opens the URL in the PC's default browser |
| `terminal.run` | `folder` and `run` (a list of the program and its arguments) | Runs the program in a terminal window on the PC, which closes when the program exits |
| `notify` | `title`, `text` | Shows a pop-up card on the PC, replacing the mod's previous card |
| `phone.notify` | `title`, `text` | Shows a notification on the phone |
| `phone.ring` | | Rings the phone |
| `phone.send` | `path` | Sends a file to the phone after you confirm on the PC |
| `phone.clip` | `text` | Copies text to the phone's clipboard |

If an act cannot run, Duet returns a plain-text error such as "The phone is not connected" or "Files is switched off in Duet".

### Icons

`icon` is one of the names in [`design/icons.json`](https://github.com/Project-Graphite/duet/blob/main/design/icons.json), such as `bulb`, `monitor`, `power` or `lock`. Duet draws a puzzle piece for a name it doesn't know.

### While the phone shows the PC's screen

An HTTP mod can specify an optional path in `mod.json`, such as `"viewing": "viewing"`. Duet sends `30` (plain text) before a PC screen session starts and every 10 seconds while it runs, then `0` when it ends. The number is the lease duration in seconds, letting display-management apps keep screens awake during a session. The response body is ignored.

### Limits

| What | Limit |
| :--- | :--- |
| A view or a notice | 173,397 bytes, so it fits within one session message line. `hello` reports this limit in `limits.view`. Paginate long content with `earlier` |
| Views of one widget | 2 per second; the latest update is always delivered |

Response timeouts and all other limits follow [the standard](https://github.com/Project-Graphite/modules/blob/main/mods/docs/standard.md#limits). For the PC-to-phone protocol, see [Mods between the PC and the phone](mods-link.md).

## Mods made for Duet 3.0

Mods in `%LOCALAPPDATA%\Duet\mods` continue to work and remain enabled if they were active. Put new mods in `%LOCALAPPDATA%\Graphite\mods`. If both folders contain a mod with the same ID, the one in `Graphite` takes precedence.
