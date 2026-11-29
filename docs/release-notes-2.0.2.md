Duet 2.0.2 makes both apps quieter, better aligned and smoother.

## What's new

- **Motion on both apps:** pages and tabs slide and fade, buttons respond to hover and press,
  sections open smoothly, switches and choices slide, and status changes fade. It follows the
  system's animation setting on each device.
- **On Windows:** main buttons are outlined instead of solid, page titles and content line up on
  every page, Settings controls share one column, each view shows its state once, quick actions sit
  in an even grid, the Calls widget is a short list and the dial pad is centred.
- **On the phone:** missing permissions are one "things to finish" row instead of stacked cards,
  side-by-side widgets are the same height, feature pages show one status line, the selected option
  in a choice row is clear, disabled switches say why, the PC tab stays while paired, and landscape
  Home has a compact header.

## Upgrading

Open About in Duet for Windows and choose **Install and restart**; the phone then offers its
update. On anything older than 1.4.0, install `Duet-Setup-2.0.2.exe` and `Duet-2.0.2.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.0.2.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
