Duet 1.4.0 updates itself. This is the last release you install by hand.

## What's new

- **Updates from inside Duet.** Duet for Windows checks GitHub for a newer release, downloads it in
  the background and shows **Install and restart** in About. Windows asks once for administrator
  rights, and Duet comes back by itself.
- **The phone updates from the PC.** When the PC has a newer phone app, the phone shows **Update**.
  The file travels over the paired link; the phone never goes online for it. The first time,
  Android asks you to let Duet install apps; after that, Android 12 and later can update without
  asking.
- **Only genuine files.** Duet installs a file only when it comes from this repository's GitHub
  releases and matches the SHA-256 GitHub publishes for it. Android also refuses any phone app not
  signed with the same key as the one you have.
- **Your choice.** "Check for updates automatically" in Settings turns the checks off. The privacy
  policy describes what the check sends.

## Upgrading

Install both by hand this once: `Duet-Setup-1.4.0.exe` on the PC and `Duet-1.4.0.apk` on the
phone. The phone keeps its pairing. From the next release on, both update from inside Duet.

## Verify the download

The files are built by GitHub Actions from this repository and are not code-signed yet, so your
browser and Windows may warn. To check a file is genuine:
`gh attestation verify Duet-Setup-1.4.0.exe --repo Project-Graphite/duet`.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
