# Mods of your own

A personal mod connects Duet to an app of yours that runs on this PC and answers over HTTP. It puts that app's switches on the phone's Home and in `Ctrl+K`. It is a folder with one file, `mod.json`, in `%LOCALAPPDATA%\Duet\mods\<folder name>\`.

Duet reads the folder when it starts. A new mod is off. Switch it on at the PC under Settings, **More options**, **Personal mods**, which shows only when there is a mod. A mod only talks to this PC and runs no program, and while it is off Duet asks it nothing. One that cannot work says there what is wrong with it. To remove a mod, delete its folder and start Duet again.

## The file

```json
{
  "name": "Desk lamp",
  "about": "One plain sentence.",
  "address": "http://localhost:5000",
  "state": "state",
  "press": "press",
  "keys": [
    { "id": "lamp", "title": "Lamp", "icon": "bulb", "on": "Lamp" },
    { "id": "away", "title": "Leave", "icon": "power", "on": "Away", "tile": true }
  ],
  "viewing": "viewing"
}
```

A field Duet does not know is an error.

| Field | Meaning |
| :--- | :--- |
| `name`, `about` | The name of the app and what the mod does, shown beside the switch |
| `address` | `http://localhost:` or `http://127.0.0.1:` and a port |
| `state` | The path that says how things are. Needed with `keys` |
| `press` | The path a pressed key is sent to. Needed with `keys` |
| `keys` | The keys on the phone and in `Ctrl+K`. They show while the app runs |
| `viewing` | Optional path that is told while the phone shows the PC's screen, see [below](#while-the-phone-shows-the-pcs-screen) |

Every field of a key is needed except `tile`:

| Field | Meaning |
| :--- | :--- |
| `id` | What Duet sends when the key is pressed: small letters, digits and hyphens |
| `title` | The name of the key |
| `icon` | One of the names in [`design/icons.json`](https://github.com/Project-Graphite/duet/blob/main/design/icons.json), such as `bulb`, `monitor`, `power` or `lock` |
| `on` | The name in the state that is `true` while it is on |
| `tile` | `true` makes the key a Quick Settings tile and an action of the phone's widget too. There is one such key: the first one found |

## What the app answers

`GET /state` returns one object with what `on` names:

```json
{ "Lamp": true, "Away": false }
```

`POST /press` gets the key's `id` as plain text and switches it over. It returns a sentence for the person who pressed, or a problem:

```json
{ "Say": "The lamp is on" }
```

```json
{ "Error": "The lamp did not answer" }
```

Duet reads the state when the phone connects, after every press and every 5 seconds while the phone's Home is open (once a minute while saving mobile data). It waits up to 20 seconds for an answer.

## While the phone shows the PC's screen

With `viewing`, Duet sends `30` as plain text before the picture starts and every 10 seconds after that, and `0` when it ends. The number is how many seconds to believe it for. An app that switches displays off can use this to leave them on meanwhile. The answer is not used.