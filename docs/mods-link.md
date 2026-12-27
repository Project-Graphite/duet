# Mods between the PC and the phone

Mods run on the PC. The phone shows their pages, widgets, keys and notices and sends back what the person presses and writes. This page is what the two say to each other about it.

What a mod is, what a view, a row, a button and a notice can have, and what `press`, `open`, `with` and `once` mean is in [the mods standard](https://github.com/Project-Graphite/modules/blob/main/mods/docs/standard.md). It is not repeated here: the phone gets views and notices the way the mod wrote them.

Both apps speak all of this: Duet for Windows in `windows/src/Features/Mods`, Duet for Android in `feature/mods`. Duet for Android up to 3.0 speaks [an older part](#an-older-duet-on-the-other-side) of it.

1. [Who does what](#who-does-what)
2. [An older Duet on the other side](#an-older-duet-on-the-other-side)
3. [What the phone says](#what-the-phone-says)
4. [What the PC says](#what-the-pc-says)
5. [Views](#views)
6. [Pressing and writing](#pressing-and-writing)
7. [Notices](#notices)
8. [Limits](#limits)

All messages are JSON lines on the [session](architecture.md) between the PC and the paired phone, with the name in `t`. A field that is missing, empty, `false` or `null` means the same. Both sides skip messages and fields they do not know.

A session that goes on over another route, such as from Wi-Fi to Away mode, loses nothing, and nothing is said again. After a **new** session both sides start from nothing: the phone says `modsLook` and `modsShown` again, and the PC sends everything whole.

## Who does what

| The PC | The phone |
| --- | --- |
| Finds, gets, starts and stops mods, and asks the person for consent | Shows mods that are on. It cannot add one or switch one on |
| Sends a view only while the phone shows it, and only when it changed | Says what is on its screen |
| Keeps the last view of a widget, so it is there at once | Keeps the rows of a view that is on its screen |
| Asks again for a view with `again` | Asks for the rows of `earlier` when the person scrolls there |
| Holds back notices with `away` while the PC is in use, and leaves out those with an `at` the person has seen | Raises, changes and takes back notifications, and raises none whose `about` is on its screen |
| Never lets a kept text through twice | Names, keeps and resends kept texts, and shows how each one stands |
| | Asks for the phone to be unlocked before a `guarded` button |

## An older Duet on the other side

The version of this link is the number `v`. It is `2` here.

**Duet 3.0 on the phone.** It says `modsLook` without `v`, when it connects and then every 5 seconds while its Home page is open. The PC answers with the same `mods` message, of which 3.0 reads only `keys`, and sends it again when a key changes. The keys count as shown for 15 seconds after each `modsLook`. No views and no notices are sent. A press works as before.

Duet up to 3.0 had agents built in and remembers whether the PC offers them. So on every new session the PC says `{"t": "beacon", "available": false, "reason": "off"}` once, and the Agents tab of such a phone goes away. A newer phone skips it.

**Duet 3.0 on the PC.** It answers `modsLook` with a `mods` message without `v`. Then the phone has only keys, and keeps asking with `modsLook`, every 5 seconds while keys are on the screen and every 60 seconds while it saves data. `modsShown` and `modAsk` are not understood there and get no answer.

## What the phone says

### `modsLook`

```json
{"t": "modsLook", "v": 2}
```

Once, first, on every new session. The answer is `mods`. After that the PC sends every change by itself.

### `modsShown`

```json
{"t": "modsShown", "keys": true, "notices": true, "views": [
  {"id": 7, "mod": "agents", "widget": "sessions"},
  {"id": 8, "mod": "agents", "with": {"session": "4f2c"}}
]}
```

What the phone shows now, whole, after every change and once on every new session.

| Field | Meaning |
| --- | --- |
| `keys` | Keys of mods are on the screen. The PC asks the apps behind them for their state only then |
| `notices` | A notice would reach the person: the phone may notify, and notices of mods are not switched off. It stays `true` while the app is in the background |
| `views` | Every view on the screen: a widget, a page, a sheet, and each line that is unfolded with `here` |

A view has a number, `id`, that the phone gives it when it comes on the screen. The number is new each time, also when the same view comes back. It names either a `widget` of the mod, which includes one with `page`, or the `with` of something that was opened.

Leave a view out as soon as nobody looks at it: another page is in front, the app is in the background or the screen is off. The PC then sends nothing for it, and a mod that runs only while it is shown can end.

### `modAsk`

```json
{"t": "modAsk", "request": 12, "mod": "agents", "what": "press", "with": {"approve": 31}}
```

Something the person did. The answer is `modAnswer` with the same `request`, a number the phone counts up.

| Field | Meaning |
| --- | --- |
| `what` | `press`, or `open` for the rows of `earlier` |
| `with` | What stands in `press` or `earlier` |
| `text`, `chosen` | From a `write` row or a button with `write`, and the list of ids from a `choose` row |
| `once` | The name of a [kept text](#pressing-and-writing) |

A page or a sheet is not opened with `modAsk`. Put it in `views` of `modsShown`, and its view comes.

### `modPress`

```json
{"t": "modPress", "request": 13, "key": "stagehand.lights"}
```

A key was pressed. `key` is its `id` from `mods`. The answer is `modPressed`. A `key` that is not in `mods` now gets no answer.

## What the PC says

### `mods`

```json
{"t": "mods", "v": 2,
 "mods": [{"id": "agents", "name": "Agents", "icon": "sparkle", "state": "ready", "words": "",
           "widgets": [{"id": "sessions", "name": "Agents", "about": "Every agent, with what needs you first", "icon": "sparkle", "page": true, "width": 4, "height": 4}]}],
 "keys": [{"id": "stagehand.lights", "title": "Lights", "icon": "bulb", "app": "Stagehand", "tile": false, "running": true, "on": false}]}
```

The mods that are on, whole, after every change. A mod that is not in it is off or gone: close its pages and drop its widgets and notices.

| Field of a mod | Meaning |
| --- | --- |
| `id`, `name`, `icon` | An unknown icon is drawn as `puzzle` |
| `state`, `words` | How it stands: `ready`, `starting`, `setup`, `absent`, `trouble` or `unfit`, and that in one sentence. When it is not `ready`, show `words` above what the mod showed last |
| `widgets` | As in its `mod.json`. One with `page` gets a page of its own, and any can stand on Home |

| Field of a key | Meaning |
| --- | --- |
| `id` | For `modPress`: the mod and the key with a dot between |
| `title`, `icon` | What is on the key now. The title can change with `on` |
| `app` | The name of the mod |
| `tile` | This key may be the quick settings tile |
| `running` | It can be pressed. `false` while the app behind it is not running |
| `on` | It is on |

### `modView`

```json
{"t": "modView", "id": 8, "view": {"title": "Fix the parser", "about": "session/4f2c", "rows": [
  {"same": "m17"},
  {"id": "m18", "text": "Done. All tests pass.", "as": "markdown", "from": "other"}
]}}
```

The view with that number in `modsShown`. See [Views](#views).

### `modAnswer`

```json
{"t": "modAnswer", "request": 12, "value": "Approved"}
```

Either `value` or `error`. An `error` is a sentence for the person. A `value` is one of these:

| `value` | Meaning |
| --- | --- |
| Missing | Done, and there is nothing to say |
| A text | Show it for a moment |
| `{"say", "view", "close"}` | Show `say`, put `view` in the place of the view the button was in, or close that view. Each may be missing |
| A view | To `open` |
| `{"later": "…"}`, `{"unsure": true}` | Only with `once`, see [below](#pressing-and-writing) |

### `modPressed`

```json
{"t": "modPressed", "request": 13, "ok": true, "text": "Lights off"}
```

`text` is for the person and may be missing.

### `modNotices`

```json
{"t": "modNotices", "notices": [{"mod": "agents", "id": "request/31", "title": "Fix the parser", "text": "Run cargo test?", "about": "session/4f2c",
  "buttons": [{"title": "Approve", "press": {"approve": 31}, "strong": true, "guarded": true}, {"title": "Deny", "press": {"deny": 31}}]}], "more": true}
```

See [Notices](#notices).

### `modNotify`

```json
{"t": "modNotify", "mod": "dice", "title": "Dice", "text": "A six"}
```

Raise this notification once. A mod asked for it with the act `phone.notify`. It does not belong to `modNotices`, and nothing takes it back. A mod gets an error instead when the phone has Duet 3.0.

## Views

**When one comes.** When a number is new in `modsShown`, its view comes at once, whole. A widget comes the way the PC last had it, and a `with` is asked of the mod first. After that a view comes only when it changed, and only the newest when it changes quickly, see [Limits](#limits). When a mod starts again after a crash, open views are asked again by themselves.

**Only the rows that changed.** A row that has an `id` and is the same as in the last `modView` with this number comes as `{"same": "<its id>"}`. Put the row you have there. All other rows, and everything beside `rows`, are always there in full. The order of `rows` is always the new one. So keep the rows of the last `modView` for each number, apart from what a `modAnswer` put in its place.

**A view that cannot be opened** comes as `{"problem": "<a sentence>"}`, also when the mod answered with an error.

**`again`** is done by the PC. The phone does nothing for it.

**`earlier`.** Ask for it with `modAsk` and `what: "open"`, and put the rows above. They belong to the phone from then on: a new `modView` does not take them away while the row they were put above is still in it. When that row is gone, drop them. The `earlier` of the answer is the next one to ask for.

**`here`.** An unfolded line is a view with a number of its own. It ends when the line is folded or when its row is gone.

**`at`** is counted on by the phone. No view is sent because time went by.

**What is not drawn.** Skip a row of a kind you do not know. Text from a mod is text: no HTML, no address is opened without a tap, and pictures are only icon names.

## Pressing and writing

A button and a line with `press` send `modAsk` with `what: "press"`. With `open` they put a new view on the screen. `hold`, `confirm` and `guarded` are done by the phone before anything is sent.

The PC answers after at most 18 seconds: 3 for a mod that has to start and 15 for its answer. When the session ends before an answer came, nobody knows whether it was done. Say that, and send nothing again by yourself, except a kept text.

**Kept texts.** A `write` row with `keep` works without the PC too.

1. The phone gives the text a random name of at least 16 characters, keeps it with the mod, `with`, `chosen` and the `about` of the row, and shows it at the end of the view with that `about`, or of the view with the same `with`.
2. It sends `modAsk` with the name in `once`. When it is not connected, it waits.
3. It acts on the answer:

| Answer | The text is | What the phone does |
| --- | --- | --- |
| Any other `value` | Sent | Drops it when the next view of its place comes |
| `{"later": "…"}` | Waiting | Shows the sentence. Sends it again with the same name after the next `modView` of this mod or on the next new session, not sooner than 5 seconds later |
| `{"unsure": true}` | Unsure | Says that it may have arrived. Only the person sends it again, with a new name, or takes it back |
| `error` | Failed | Shows the sentence. Only the person sends it again, with a new name |
| None, because the session ended | Waiting | Sends it again with the same name on the next new session |

The same name is never sent to the mod twice, whatever happens in between, so sending again with the same name is always safe. The PC knows the answer for a day and the name for the last 5,000 texts. When it knows the name and not the answer, it says `unsure`.

Once a text is with the PC, it cannot be taken back.

## Notices

`modNotices` has every notice that waits now and may reach the person. It comes after `modsShown` first says `notices`, also when there are none, and then after every change. A notice that is not in it any more is over: take it back, whoever answered it.

When there are many, they come in parts. Each part but the last has `more: true`. Put them together and act when the last one is there. Another message can come in between, but never a part of another list.

Notices belong together by `mod` and `id`. A notice with the same `mod` and `id` is the same one: change it without a sound, and do not raise it again after the person swiped it away.

**`away`.** Such a notice is only for a person who is not at the PC. The PC leaves it out while it is unlocked and was used in the last 2 minutes, puts it in when that is over, and takes it out again when the person comes back. With `at`, it is left out for good when the PC was used after that time. The phone has nothing to do for it.

**`about`.** When a view with the same `about` is on the phone's screen, do not raise the notice. Raise it when that view is closed and the notice still waits. Take back one that is up when such a view is opened.

**`until`.** Take it back then. The PC leaves it out after that too.

**`quiet`.** No sound and no vibration.

**`open` and buttons.** A tap on the notice opens the mod's page with the `with` of `open`. A button sends `modAsk` with `what: "press"`, and with `text` when it has `write`. A `guarded` button asks for the phone to be unlocked first.

Put several notices of one mod together under its name.

## Limits

| What | Limit |
| --- | --- |
| A line on the session, in both directions | 1 MiB |
| A view | 173,397 bytes. That is a sixth of what fits on a line, because `<`, `>`, `&` and `'` can take six times the room on the way. The mod is told this size, and gives long things in parts with `earlier` |
| An answer | What fits on a line. A longer one comes as `Too long to show here` |
| A notice | The size of a view. A longer one is left out |
| A part of `modNotices` | The size of a view, or one notice |
| Changes of `mods`, of a view and of the notices | At most every 0.5 seconds, and every 3 seconds while the phone saves data in Away mode. The first one comes at once, and so do a view that was just put on the screen and every answer |
| Waiting for an answer of a mod | 15 seconds, and 3 more when it has to start |

A phone waits 30 seconds for a `modAnswer` or `modPressed` before it says that the PC did not answer.
