Duet 2.0.1 brings back the monochrome Graphite look and cleans up both apps.

## What's new

- **The Graphite look is back:** ink on paper, colour only for status. Dark is the default; Light
  and System stay available under Appearance.
- **A cleaner layout everywhere:** nothing overlaps or gets cut off at any window size, scaling or
  text size; repeated labels, extra buttons and decorative borders are gone; every view and widget
  shares one frame with one main action.
- **Dashboards that fit their content:** empty widgets shrink to one line and widgets pack without
  gaps.
- **On Windows:** a Ctrl+K command palette, keyboard shortcuts in tooltips, and one pane at a time
  in a narrow window. The menu can be collapsed again.
- **On the phone:** a side rail and side-by-side views on landscape, tablets and foldables, titles
  that collapse as you scroll, predictive back, and one compact "things to finish" row.

## Upgrading

Open About in Duet for Windows and choose **Install and restart**; the phone then offers its
update. On anything older than 1.4.0, install `Duet-Setup-2.0.1.exe` and `Duet-2.0.1.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-2.0.1.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
