Duet 1.3.0 brings the two apps closer together: the clipboard syncs, settings are shared, and you
can ring or lock the PC from the phone. The screen goes up to 120 fps, the camera gets orientation,
quality and 60 fps, and an optional extension shows your PC's Claude agents on the phone.

## Highlights

- **Clipboard sync:** copy on the PC, paste on the phone. Phone to PC when you open Duet, tap Send
  clipboard, share text to Duet or copy in the mirror window.
- **Shared settings:** change audio, camera, screen and clipboard options on either device.
- **Find my device both ways:** ring the phone from the PC, ring or lock the PC from the phone.
- **Device information:** each app shows the other device's battery, storage, display and network.
- **Screen up to 120 fps**, with Smoothness, Sharpness and Quality settings.
- **Camera:** orientation, quality and 60 fps where the phone's camera offers it.
- **Copy, cut and paste** from the mirror window.
- **Beacon extension:** see and answer Claude agents from the phone. Off by default.
- **New installer** with the licence, privacy policy and terms, a camera option and a QR code for
  the phone app.
- **The phone is silent by default** while the PC plays its sound.
- **Clearer connection states** on both apps, and a fix for phones whose Duet app was reinstalled.

The full list is in [CHANGELOG.md](https://github.com/Project-Graphite/duet/blob/main/CHANGELOG.md).

## Upgrading

- Update **both** apps: install `Duet-Setup-1.3.0.exe` on the PC and `Duet-1.3.0.apk` on the phone.
- The setup updates the Duet camera with everything else; close any app that uses the camera first.
- Silent installs: the camera is now a setup option. Use `/VERYSILENT /TASKS=startup,camera` to
  keep it. A silent run without `camera` in `/TASKS` removes the Duet camera from the PC.
- The phone asks once, on a "Before you share" page, before it first shares its screen, sound or
  camera.

## Known limits

- The downloads are not code-signed yet, so your browser, Windows SmartScreen and Android warn
  about them. Check them as below.
- Clipboard from phone to PC is not automatic in the background: Android lets apps read the
  clipboard only at the moments listed above.
- 120 fps for the screen and 60 fps for the camera depend on the phone's display and camera.
- The camera needs Windows 11.

## Verify the download

Releases are built by GitHub Actions from this repository and carry a build attestation:

```powershell
gh attestation verify Duet-Setup-1.3.0.exe --repo Project-Graphite/duet
gh attestation verify Duet-1.3.0.apk --repo Project-Graphite/duet
```

Or compare `Get-FileHash Duet-Setup-1.3.0.exe` with the SHA-256 GitHub shows next to the file on
this page.

Privacy: everything stays between your phone and your PC. See
[PRIVACY.md](https://github.com/Project-Graphite/duet/blob/main/PRIVACY.md).
