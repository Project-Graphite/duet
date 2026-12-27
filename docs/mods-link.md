# Mods between the PC and the phone

Mods run on the PC. The phone displays their pages, widgets, keys and notices, and sends user actions and text back to the PC. This document specifies the protocol between the two apps.

Mod manifests, views, rows, buttons, notices and fields such as `press`, `open`, `with` and `once` are defined in [the mods standard](https://github.com/Project-Graphite/modules/blob/main/mods/docs/standard.md). Views and notices are forwarded to the phone as produced by the mod.

Implemented in `windows/src/Features/Mods` (Windows) and `feature/mods` (Android). Duet for Android 3.0 and earlier uses the [legacy subset](#compatibility-with-duet-30).

1. [Responsibilities](#responsibilities)
2. [Compatibility with Duet 3.0](#compatibility-with-duet-30)
3. [Phone-to-PC messages](#phone-to-pc-messages)
4. [PC-to-phone messages](#pc-to-phone-messages)
5. [Views](#views)
6. [Actions and input](#actions-and-input)
7. [Notices](#notices)
8. [Limits](#limits)

All messages are JSON lines over the [session](architecture.md) between the PC and the paired phone, with the message type in `t`. Missing, empty, `false` and `null` fields are treated identically. Both sides ignore unknown message types and fields.

When a session moves to another route (such as Wi-Fi to Away mode), nothing is lost or resent. On a **new** session, both sides start fresh: the phone sends `modsLook` and `modsShown` again, and the PC sends the full state.

## Responsibilities

| PC | Phone |
| --- | --- |
| Discovers, installs, starts and stops mods, and asks the user for consent | Displays enabled mods; cannot install or enable them |
| Sends views only while visible on the phone, and only when changed | Reports what is currently visible on screen |
| Caches each widget's latest view for immediate delivery | Caches rows of currently open views |
| Polls views with `again` | Requests `earlier` rows when the user scrolls up |
| Holds `away` notices while the PC is active, and omits `at` notices already seen at the PC | Shows, updates and dismisses notifications; suppresses any whose `about` view is open |
| Deduplicates queued messages so none run twice | Assigns IDs to queued messages, stores and resends them, and displays their status |
| | Requires unlocking the phone before a `guarded` button |

## Compatibility with Duet 3.0

The protocol version in `v` is `2`.

**Duet 3.0 on the phone:** Sends `modsLook` without `v` on connect and every 5 seconds while Home is open. The PC responds with the same `mods` message (Duet 3.0 reads only `keys`) and resends it when a key changes. Keys count as visible for 15 seconds after each `modsLook`. No views or notices are sent; key presses work as before.

Duet 3.0 and earlier had built-in agent support and remembered whether the PC offered it. On every new session, the PC sends `{"t": "beacon", "available": false, "reason": "off"}` once so older phone apps hide the legacy Agents tab. Newer phone apps ignore it.

**Duet 3.0 on the PC:** Responds to `modsLook` with a `mods` message without `v`. The phone then shows keys only and polls with `modsLook` every 5 seconds while keys are visible (every 60 seconds while saving mobile data). `modsShown` and `modAsk` are unsupported and receive no reply.

## Phone-to-PC messages

### `modsLook`

```json
{"t": "modsLook", "v": 2}
```

Sent once at the start of every new session. The PC replies with `mods`, then pushes subsequent changes automatically.

### `modsShown`

```json
{"t": "modsShown", "keys": true, "notices": true, "views": [
  {"id": 7, "mod": "agents", "widget": "sessions"},
  {"id": 8, "mod": "agents", "with": {"session": "4f2c"}}
]}
```

Full snapshot of what the phone is currently displaying, sent once per new session and on every change.

| Field | Meaning |
| --- | --- |
| `keys` | Whether mod keys are visible on screen. The PC polls backing apps for state only while this is `true` |
| `notices` | Whether mod notifications can reach the user (notification permission granted and mod notifications enabled). Remains `true` in the background |
| `views` | Every view currently on screen: widgets, pages, sheets and any row expanded with `here` |

Each view receives a fresh numeric `id` from the phone whenever it appears on screen, even if reopened. It identifies either a mod `widget` (including `page` widgets) or an opened `with` payload.

Remove a view as soon as it is no longer visible (covered by another page, app backgrounded or screen off). The PC then stops sending updates for it, allowing on-demand mods to stop.

### `modAsk`

```json
{"t": "modAsk", "request": 12, "mod": "agents", "what": "press", "with": {"approve": 31}}
```

Sent for a user action. The PC replies with `modAnswer` using the same incrementing `request` number.

| Field | Meaning |
| --- | --- |
| `what` | `press` for a button or row action, or `open` to load rows from `earlier` |
| `with` | The payload from `press` or `earlier` |
| `text`, `chosen` | Input from a `write` row or write button, and selected IDs from a `choose` row |
| `once` | Unique ID of a [queued message](#actions-and-input) |

Do not use `modAsk` to open a page or sheet; add it to `views` in `modsShown` instead.

### `modPress`

```json
{"t": "modPress", "request": 13, "key": "stagehand.lights"}
```

Sent when a key is pressed. `key` is its `id` from `mods`. The PC replies with `modPressed`. Unknown keys receive no reply.

## PC-to-phone messages

### `mods`

```json
{"t": "mods", "v": 2,
 "mods": [{"id": "agents", "name": "Agents", "icon": "sparkle", "state": "ready", "words": "",
           "widgets": [{"id": "sessions", "name": "Agents", "about": "Every agent, with what needs you first", "icon": "sparkle", "page": true, "width": 4, "height": 4}]}],
 "keys": [{"id": "stagehand.lights", "title": "Lights", "icon": "bulb", "app": "Stagehand", "tile": false, "running": true, "on": false}]}
```

Full list of enabled mods, sent after every change. Any mod absent from this list is disabled or removed: close its pages and drop its widgets and notices.

| Mod field | Meaning |
| --- | --- |
| `id`, `name`, `icon` | Unknown icons fall back to `puzzle` |
| `state`, `words` | Status (`ready`, `starting`, `setup`, `absent`, `trouble` or `unfit`) and a one-sentence description. When not `ready`, show `words` above the mod's last cached content |
| `widgets` | From `mod.json`. Widgets with `page` get their own tab/page; any widget can appear on Home |

| Key field | Meaning |
| --- | --- |
| `id` | Used in `modPress`: `<mod>.<key>` |
| `title`, `icon` | Current label and icon (`title` may change with `on`) |
| `app` | Mod name |
| `tile` | Whether this key can be used as a Quick Settings tile |
| `running` | Whether it can be pressed (`false` while the backing app is not running) |
| `on` | Active state |

### `modView`

```json
{"t": "modView", "id": 8, "view": {"title": "Fix the parser", "about": "session/4f2c", "rows": [
  {"same": "m17"},
  {"id": "m18", "text": "Done. All tests pass.", "as": "markdown", "from": "other"}
]}}
```

Content for the matching view `id` in `modsShown`. See [Views](#views).

### `modAnswer`

```json
{"t": "modAnswer", "request": 12, "value": "Approved"}
```

Contains either `value` or `error` (a user-facing error sentence). `value` can be:

| `value` | Meaning |
| --- | --- |
| Missing | Completed with no message to show |
| String | Brief confirmation message to display |
| `{"say", "view", "close"}` | Optional confirmation message (`say`), replacement view for the current view (`view`), or close flag (`close`) |
| View object | Response to an `open` request |
| `{"later": "…"}`, `{"unsure": true}` | Used only with `once`; see [Actions and input](#actions-and-input) |

### `modPressed`

```json
{"t": "modPressed", "request": 13, "ok": true, "text": "Lights off"}
```

`text` is an optional user-facing status message.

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

Displays a one-off notification requested by a mod via `phone.notify`. Separate from `modNotices` and never dismissed remotely. Returns an error to the mod if the phone runs Duet 3.0.

## Views

**Delivery:** When a new view `id` appears in `modsShown`, the PC sends the full view immediately (cached for widgets; fetched from the mod for `with`). Subsequent updates are sent only when content changes, rate-limited under rapid changes (see [Limits](#limits)). When a mod restarts after a crash, open views are requested again automatically.

**Row deduplication:** If a row has an `id` and is unchanged since the last `modView` for that view `id`, the PC sends `{"same": "<its id>"}` instead of the full row; reuse the cached row. All other rows and top-level fields are sent in full, and `rows` always reflects the current order. Cache the rows from the last `modView` per view `id` (excluding inline replacements from `modAnswer`).

**Errors:** A view that fails to open is returned as `{"problem": "<a sentence>"}`, including when the mod returns an error.

**`again`:** Handled by the PC; no action needed on the phone.

**`earlier`:** Request older rows using `modAsk` with `what: "open"` and prepend them above the existing rows. The phone owns those rows: subsequent `modView` updates keep them while the anchor row remains present, and drop them once it disappears. Use `earlier` from the response for the next page.

**`here`:** An expanded row is tracked as its own view `id` and ends when collapsed or when its parent row disappears.

**`at`:** Relative timestamps update locally on the phone; no `modView` is sent just for elapsed time.

**Rendering rules:** Ignore unknown row types. Render mod text as plain text (no HTML, no automatic link opening, and icons by name only).

## Actions and input

Buttons and rows with `press` send `modAsk` with `what: "press"`. Items with `open` add a new view to `modsShown`. The phone handles `hold`, `confirm` and `guarded` locally before sending.

The PC responds within 18 seconds (up to 3 seconds to start a mod plus 15 seconds for its reply). If the session ends before a reply arrives, the outcome is unknown: inform the user and do not retry automatically, except for queued messages.

**Queued messages:** A `write` row with `keep` works offline:

1. The phone generates a random ID (at least 16 characters), saves the message with its mod, `with`, `chosen` and row `about`, and displays it at the bottom of the matching view (by `about` or `with`).
2. It sends `modAsk` with that ID in `once` (or waits until connected).
3. It handles the response:

| Response | Status | Phone behaviour |
| --- | --- | --- |
| Any other `value` | Sent | Drops the local copy when the next view update for that view arrives |
| `{"later": "…"}` | Waiting | Shows the message and retries with the same ID after the next `modView` for this mod or on the next new session (at least 5 seconds later) |
| `{"unsure": true}` | Unsure | Tells the user it may have been delivered. Only retries (with a new ID) or discards if the user chooses to |
| `error` | Failed | Shows the error. Only retries (with a new ID) if the user chooses to |
| No response (session ended) | Waiting | Retries with the same ID on the next new session |

The PC deduplicates by ID, so retrying with the same ID never delivers a message to the mod twice. The PC caches replies for one day and remembers the last 5,000 IDs; if it recognises an ID after its reply expired, it returns `unsure`.

Once delivered to the PC, a message cannot be recalled.

## Notices

`modNotices` contains all active notifications eligible for the phone. The PC sends it after `modsShown` first sets `notices` to `true` (even if empty), and after every change. Any notice missing from a new list is no longer active and should be dismissed.

Large lists are split across multiple messages; every chunk except the last sets `more: true`. Buffer chunks and apply the full list when the final chunk arrives. Other message types may interleave, but chunks of different notice lists never interleave.

Notices are keyed by (`mod`, `id`). Updating an existing notice replaces it silently, and a notice dismissed by the user is not shown again.

**`away`:** Intended only when the user is away from the PC. The PC omits it while unlocked and used within the last 2 minutes, sends it once idle, and removes it when the user returns. If `at` is set, it is permanently omitted if the PC was used after that timestamp. Handled entirely by the PC.

**`about`:** Suppress the notification while a view with the same `about` is open on the phone. Show it if still active when the view closes, and dismiss it if such a view opens.

**`until`:** Dismiss at this time. The PC also omits expired notices.

**`quiet`:** Show without sound or vibration.

**`open` and buttons:** Tapping the notification opens the mod's page with `open`. Tapping a button sends `modAsk` with `what: "press"` (plus `text` if `write` is set). A `guarded` button requires unlocking the phone first.

Group multiple notices from the same mod under the mod's name.

## Limits

| Item | Limit |
| --- | --- |
| Session message line (either direction) | 1 MiB |
| View | 173,397 bytes (one-sixth of a session line, accounting for JSON escaping of `<`, `>`, `&` and `'`). The mod receives this limit and paginates long content with `earlier` |
| Answer | Fits within one session line; longer answers return `Too long to show here` |
| Notice | Same size as a view; larger notices are omitted |
| `modNotices` chunk | Same size as a view, or a single notice |
| Updates to `mods`, views and notices | At most every 0.5 seconds (every 3 seconds when saving mobile data in Away mode). Initial updates, newly opened views and replies are sent immediately |
| Mod reply timeout | 15 seconds, plus 3 seconds if the mod needs to start |

The phone waits 30 seconds for a `modAnswer` or `modPressed` before reporting that the PC did not respond.
