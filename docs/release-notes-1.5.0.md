Duet 1.5.0 lets you choose which way the clipboard syncs.

## What's new

- **Four clipboard modes:** Off, PC to phone, Phone to PC and Both ways, chosen on either app. Your
  current setting carries over. **Send clipboard now** works in every mode.
- **Phone to PC by itself:** while the mode includes Phone to PC, the phone notices when you copy
  with a text field's Copy or Cut button, or when Android shows its "copied" pop-up, and sends the
  text at once. Passwords and other clips Android marks as sensitive are never sent.

## Good to know

- Automatic phone-to-PC copying keeps **Duet control** on in Accessibility while that mode is on.
  With Hands-free extras set up, Duet switches it with the mode by itself; otherwise the Clipboard
  card takes you to the setting.
- Android does not let apps read the clipboard in the background, so copies made without a text
  field's Copy button (for example an app's own "Copy link") go across when you open Duet or tap
  Send clipboard. Some phones, including Samsung's, may not report every copy the standard way.

## Upgrading

On 1.4.0 or later, open About in Duet for Windows and choose **Install and restart**; the phone then
offers its update. On anything older, install `Duet-Setup-1.5.0.exe` and `Duet-1.5.0.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-1.5.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
