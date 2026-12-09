# Getting started

## What you need

- A Windows 10 or 11 (64-bit) PC.
- An Android phone with Android 8 or later.
- Both on the same Wi-Fi network, or paired over Bluetooth.

## Install

1. Open the [latest release](https://github.com/Project-Graphite/duet/releases/latest).
2. On the PC, run `Duet-Setup-x.y.z.exe`. It asks for administrator rights once.
3. On the phone, open the release, download `Duet-x.y.z.apk` and install it.

The downloads are not code-signed yet, so Windows SmartScreen and Android warn about them. Releases are built by GitHub Actions and carry a build attestation:

```powershell
gh attestation verify Duet-Setup-x.y.z.exe --repo Project-Graphite/duet
```

## Pair

1. Open Duet on both devices.
2. On the PC, choose your phone from the list. The PC finds it by its device name.
3. Check that both screens show the same six-digit code.
4. Tap **Pair**.

You pair once. From then on the two apps connect by themselves.

## Next

See [Using Duet](usage.md) for what each page does.
