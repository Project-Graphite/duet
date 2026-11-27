Duet 1.3.1 gives the Claude agents screen on the phone a proper design.

## What's new

- **What needs you comes first**, then one compact row per session with its state, project, branch,
  last message and how long ago it was active.
- **Requests you can answer at a glance:** the command in full, Allow and Deny on one row, and Deny
  and stop behind a menu that asks first. Questions show their answers as buttons; plans open in
  full for Approve or Reject.
- **Session detail:** tap a session for its last message, its steps and a reply box that keeps your
  draft.
- **One notification per request**, grouped, opening that session; the home screen shows how many
  need you.

The agents screen is part of the optional Beacon extension: switch it on in Duet for Windows under
Settings, Extensions, then on the phone under Settings, Extensions.

## Upgrading

Update both apps: `Duet-Setup-1.3.1.exe` on the PC and `Duet-1.3.1.apk` on the phone. The phone
keeps its pairing. Times and branches appear only with the new PC app.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-1.3.1.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
