# Duet

Duet puts an Android phone's screen, sound, camera, notifications, files and clipboard on a Windows PC, using two apps (Duet for Windows and Duet for Android) that connect directly to each other with no account.

## Capabilities

- Shows the phone's screen on the PC and accepts mouse and keyboard control.
- Plays the phone's sound on the PC and offers the phone's camera as a webcam on Windows 11.
- Shows the phone's notifications, SMS messages, calls and photos on the PC.
- Browses the phone's storage and sends files in both directions.
- Synchronises the clipboard.
- Takes mods, which add what Duet doesn't do itself, such as the switches of another app on the PC.
- Shows the PC's screen on the phone and accepts touch and keyboard control (off by default, enabled only at the PC).
- Away mode (off by default) keeps the phone connected from another network, through an invite-only relay that anyone can run, or directly to the PC.

## At a glance

| | |
| :--- | :--- |
| Platforms | Windows 10 or 11 (64-bit), Android 8 or later |
| Stack | Windows: C# (.NET Framework, WPF) and C++ native components. Android: Kotlin, Jetpack Compose |
| Transport | Wi-Fi or Bluetooth, TLS with certificate pinning; Away mode over the internet, through a relay or directly |
| Licence | MIT |
| Status | Released, versioned with `vX.Y.Z` tags |
| Releases | <https://github.com/Project-Graphite/duet/releases> |
| Source | <https://github.com/Project-Graphite/duet> |

## Documentation

- [Installation](installation.md): requirements, install, pairing, verification and removal.
- [Configuration](configuration.md): settings on both devices, files and where they live.
- [Features](features.md): behaviour, limits and settings of each feature.
- [Mods](mods.md): add one, or write your own.
- [Mods between the PC and the phone](mods-link.md): what the two apps say to each other about mods.
- [Architecture](architecture.md): components, discovery, pairing, routes, channels and storage.
- [Reference](reference/README.md): ports, protocol limits, command line and keyboard shortcuts.
- [Development](development.md): repository layout, build, test and CI.
- [Troubleshooting](troubleshooting.md): symptoms, causes and resolutions.

Related documents in the repository: [PRIVACY.md](https://github.com/Project-Graphite/duet/blob/main/PRIVACY.md), [SECURITY.md](https://github.com/Project-Graphite/duet/blob/main/SECURITY.md), [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).
