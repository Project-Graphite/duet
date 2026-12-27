# Mods

A mod adds something to Duet: buttons, a widget or a page of its own on your phone, or a notification. Mods run on the PC. Duet comes with none, and none does anything before you switch it on.

- [Add a mod](#add-a-mod)
- [What the phone shows](#what-the-phone-shows)
- [Write a mod](#write-a-mod)
- [What Duet has for mods](#what-duet-has-for-mods)
- [Mods made for Duet 3.0](#mods-made-for-duet-30)

## Add a mod

Open **Mods** in the menu on the left of Duet on the PC. **Installed** has the mods that are here, and **To add** has those from [the list of Project Graphite](https://github.com/Project-Graphite/modules/blob/main/mods/catalogue.json) that you don't have yet.

1. Choose **Add** on a mod. Duet downloads it and opens its page.
2. Read **What it may do**. It says whether the mod runs a program, what it sees, what it can do and which passwords or keys it asks for.
3. Choose **Switch on**.

A mod that runs a program has all the rights of your Windows account. Add one only when you trust who made it.

### Add from GitHub

**Add from GitHub** takes the address of a repository, such as `github.com/owner/repository`. Duet looks at its newest release and shows what it found before you add anything. Nobody at Project Graphite has looked at such a mod.

### On its page

| Part | What it is for |
| :--- | :--- |
| The top | How the mod stands, in its own words, such as what is missing or what went wrong. **Update**, **Try again** and **Switch off** are here when they apply |
| **What it brings** | Its widgets, pages and buttons |
| **Settings** | What the mod asks you for. Passwords and keys are kept in the Windows Credential Manager, and Duet doesn't show them again |
| **Where it comes from** | The repository or the folder, the version and who made it, with **Remove** |

- **Updates** are never installed by themselves. When there is one, the button on the mod's card says **Update**. A new version that may do more than the old one is off until you switch it on again.
- **Remove** switches the mod off and deletes it, unless another app has it on. Its settings and what it saved stay, unless you choose **Delete its settings and what it saved too**. The folder of a mod you put there yourself is never deleted.
- Other Graphite apps that take mods share the folder. A mod you add in one is there in the others too, with the same settings, and is switched on in each app separately.

## What the phone shows

- **Buttons** are on the phone's Home while the mod works, and in `Ctrl+K` on the PC. One button can also be a widget action and a Quick Settings tile.
- **Pages** are tabs beside Home and Settings, for the first two. Further ones open from Home. On a screen at least 720 dp wide, what you open in a list is shown beside it.
- **Widgets** are on Home. What a mod asks you comes first there.
- **Notifications** come with the buttons of the mod, and you can write an answer in them. None comes about something that is open on the phone's screen. **Notify me about** and the name of the mod, in Settings on the phone, switches them off for that mod. It is there once the mod has sent one.
- **Without the PC**, the phone shows what it got last and says so. A message you write in a mod that keeps it, such as one to an agent, waits on the phone and is sent when the PC connects. **Discard** takes it back until then.

Duet for Android up to 3.0 shows only the buttons. The page of the mod says so then.

A mod can keep a notification for when you are away. Duet then holds it back while the PC is unlocked and its keyboard or mouse was used in the last 2 minutes, and takes it off the phone when you come back.

The phone can't add a mod or switch one on.

## Write a mod

A mod is a folder with a `mod.json`. It either brings a program that talks over standard input and output, or connects an app that already runs on the PC and answers over HTTP. The same mod works in every Graphite app that takes mods.

- [Write a mod](https://github.com/Project-Graphite/modules/blob/main/mods/README.md#write-a-mod) starts with a small example and has the command that checks and tries one.
- [The standard](https://github.com/Project-Graphite/modules/blob/main/mods/docs/standard.md) has every field, message and limit.

To use your mod, put its folder in `%LOCALAPPDATA%\Graphite\mods`. The name of the folder is its id, in small letters, digits and hyphens. Duet lists it at once, switched off. After every change to a file in the folder it is off again until you switch it on, so that a mod that is on can't change unnoticed.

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

A mod names what it wants to read and do in `reads` and `does`. The person sees each of them in words before switching it on.

### Topics

| Topic | Value |
| :--- | :--- |
| `phone` | `{"name", "connected", "over", "battery", "charging"}`. `over` is `wifi`, `bluetooth` or `away`, and `null` when the phone isn't connected |
| `media` | What plays on the phone: `{"app", "title", "artist", "album", "playing"}`, or `null` |
| `pc-screen` | `{"viewing": true}` while the phone looks at the PC's screen |

A new value comes when something changed. Duet does not ask the phone for more because of a mod.

### Acts

| Act | With | What happens |
| :--- | :--- | :--- |
| `open` | `link`: `https://`, or `http://localhost:` or `http://127.0.0.1:` and a port | Opens it in the browser on the PC |
| `terminal.run` | `folder` and `run`, a list with the program and its arguments | Runs the program in a terminal window on the PC, which closes when the program ends |
| `notify` | `title`, `text` | Shows a card on the PC. A new one takes the place of the mod's last one |
| `phone.notify` | `title`, `text` | Shows a notification on the phone |
| `phone.ring` | | Rings the phone |
| `phone.send` | `path` | Sends a file to the phone, after the person said yes to it on the PC |
| `phone.clip` | `text` | Puts a text on the phone's clipboard |

An act that can't be done gets an error in words, such as "The phone is not connected" or "Files is switched off in Duet".

### Icons

`icon` is one of the names in [`design/icons.json`](https://github.com/Project-Graphite/duet/blob/main/design/icons.json), such as `bulb`, `monitor`, `power` or `lock`. Duet draws a puzzle piece for a name it doesn't know.

### While the phone shows the PC's screen

An app over HTTP can name one more path in its `mod.json`, such as `"viewing": "viewing"`. Duet sends `30` there as plain text before the picture starts and every 10 seconds after that, and `0` when it ends. The number is how many seconds to believe it for. An app that switches displays off can use this to leave them on meanwhile. The answer is not used.

### Limits

| What | Limit |
| :--- | :--- |
| A view or a notice | 173,397 bytes, because it has to fit on one line to the phone. `hello` tells the mod the number for a view in `limits.view`. Give long things in parts, with `earlier` |
| Views of one widget | 2 a second. The newest always comes |

How long a mod may take to answer, and all other limits, are those of [the standard](https://github.com/Project-Graphite/modules/blob/main/mods/docs/standard.md#limits). What the PC and the phone say to each other about mods is in [Mods between the PC and the phone](mods-link.md).

## Mods made for Duet 3.0

Mods in `%LOCALAPPDATA%\Duet\mods` keep working as they are. Those that were on stay on. For a new mod, use `%LOCALAPPDATA%\Graphite\mods`. When both folders have a mod with the same name, the one in `Graphite` counts.
