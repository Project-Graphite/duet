Duet 1.4.2 fixes phone updates right after the PC updated itself.

## Fixed

- The phone's **Update** no longer fails with "No answer from your PC" when Duet for Windows has
  just restarted after its own update. The PC now checks for the phone app at once when the phone
  asks or connects, instead of a minute after it starts.

## Upgrading

On 1.4.0 or later, open About in Duet for Windows and choose **Install and restart**; the phone then
offers its update. On anything older, install `Duet-Setup-1.4.2.exe` and `Duet-1.4.2.apk` by hand.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-1.4.2.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
