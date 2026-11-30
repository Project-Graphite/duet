Duet 2.7.0 makes both apps fit the screen they are on, shows what an update is doing, and adds a
PC media remote and "Open on PC" to the phone.

## What's new

- **Duet for Windows fills the window:** pages no longer stop at 1280 pixels. On a large display
  Photos and Files use the whole window, Overview adds columns, and Settings flows into two or
  three columns.
- **Interface size:** under Settings › This PC choose 90% to 150%, or press Ctrl+Plus, Ctrl+Minus
  and Ctrl+0, to make everything larger or smaller.
- **Updates you can see:** "Check now" shows the new version and what changed first. "Download and
  install" then shows a progress bar with the size and a Cancel button, and starts the install by
  itself. The phone shows the notes first and the size while it downloads.
- **PC media on the phone:** previous, play or pause, next and volume for the PC, on the phone's
  Home.
- **Open on PC:** share a link from any app on the phone to "Open on PC", tap Open, and it opens in
  the PC's browser.
- **Better previews:** a video shows its thumbnail instead of a black rectangle, and a preview can
  expand to cover the whole page.
- **Duet for Android adapts:** two columns in landscape and on wide screens, and no more broken
  words at large font sizes.
- Duet for Windows reopens where you left it.

## What changes for you

- **The progress bar appears from the next update on.** The update to 2.7.0 itself is downloaded by
  the version you have now, which still shows only "Downloading 2.7.0…". Leave it running; it takes
  a couple of minutes on a slow connection.
- **A paired phone can do two more things on the PC:** press its media and volume keys, and open
  web links while the PC is unlocked. Neither has a switch. Opening a link always asks on the phone
  first.
- **Update the PC first.** PC media and Open on PC appear on the phone once the PC is on 2.7.0.

## Upgrading

Open About in Duet for Windows and choose **Install and restart**; the phone then offers its
update. Update both: 2.7.0 apps expect each other. On anything older than 1.4.0, install
`Duet-Setup-2.7.0.exe` and `Duet-2.7.0.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.7.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
