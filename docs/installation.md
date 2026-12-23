# Installation

Duet is installed as a Windows setup program on the PC and an APK on the phone, then paired once.

## Requirements

| Component | Requirement |
| :--- | :--- |
| PC | Windows 10 or 11, 64-bit. The phone-as-webcam feature needs Windows 11 (build 22000 or later) |
| Phone | Android 8 (API 26) or later |
| Network | Both devices on the same Wi-Fi network, or paired over Bluetooth. Away mode needs neither once the devices are paired |

## Install

1. Open the [latest release](https://github.com/Project-Graphite/duet/releases/latest).
2. On the PC, run `Duet-Setup-x.y.z.exe`. The installer asks for administrator rights once.
3. Choose the installer options (see below) and select **Install**.
4. On the phone, open the release, download `Duet-x.y.z.apk` and install it.

The installer offers these options:

| Option | Default | Effect |
| :--- | :--- | :--- |
| Start Duet when I sign in | On for a new install | Adds a Startup shortcut that runs `Duet.exe --background` |
| Add a shortcut to the desktop | Off | Adds `Duet.lnk` to the desktop |
| Offer the phone as a camera on this PC | On (Windows 11 only) | Registers `DuetCamera.dll` for the whole machine |
| Add Duet phone to the Send to menu in File Explorer | On | Adds a **Duet phone** entry to the Send to menu |
| Add Send to phone with Duet to the right-click menu of files | Off | Adds a shell verb that runs `Duet.exe --send "<file>"` |

The setup also installs the `DuetHost` service (`DuetService.exe`), which is disabled until the lock screen option is switched on, a Windows Firewall rule named `Duet Away` for Away mode, and the `duet:` link type, which opens relay invites.

> [!NOTE]
> The downloads are not code-signed. Windows SmartScreen and Android show a warning on first run.

## Pair

1. Open Duet on both devices.
2. On the PC, choose the phone from the list. The PC lists phones by device name.
3. Check that both screens show the same six-digit code.
4. Tap **Pair** on the phone.

Pairing happens once per phone. Later connections are automatic.

## Verify

Releases are built by GitHub Actions and carry a build attestation:

```powershell
gh attestation verify Duet-Setup-x.y.z.exe --repo Project-Graphite/duet
```

After pairing, the PC shows the phone's name and the Home page shows its battery and connection state.

## Update

- The PC checks GitHub for a newer release a minute after it starts and every 12 hours while **Check for updates automatically** is on (the default). **Check now** checks immediately and offers **Download and install**.
- The phone never contacts the internet for updates. It receives them from the paired PC.
- Both apps are released together. Update both.

## Uninstall

1. If you use a relay, choose **Leave** under Settings, **Use Duet anywhere**. Turn Away mode off, so Duet removes the port forward from the router.
2. Uninstall Duet for Windows in Windows Settings. Uninstalling removes the service, the firewall rule and the Ctrl+Alt+Del policy change Duet made.
3. Optionally delete `%LOCALAPPDATA%\Duet` and `Downloads\Duet`.
4. Uninstall Duet for Android like any app. Files received from the PC remain in `Downloads/Duet` until deleted.
