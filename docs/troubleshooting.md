# Troubleshooting

This page lists problems that Duet reports or that follow from its design, with their causes and resolutions.

| Symptom | Cause | Resolution |
| :--- | :--- | :--- |
| Windows SmartScreen or Android warns on install | The downloads are not code-signed | Verify the build attestation with `gh attestation verify Duet-Setup-x.y.z.exe --repo Project-Graphite/duet`, then continue |
| The PC does not list the phone | The phone answers discovery only from private or link-local addresses on its own network | Put both on the same Wi-Fi network, or pair over Bluetooth |
| "Bluetooth is off on this PC." or "This PC has no Bluetooth." | **Connect over** includes Bluetooth but the radio is off or missing | Turn Bluetooth on, or set **Connect over** to Wi-Fi |
| "A VPN or firewall on this PC blocks your home network.", or Duet is in Away mode while both are at home | The VPN or firewall refuses connections to local addresses. A VPN can do that for every app, also for those its split tunneling leaves out | Allow local network traffic in it. In Windscribe: **Preferences**, **Connection**, **Allow LAN Traffic**. Duet then moves back to Wi-Fi by itself |
| The PC cannot reach the phone while the screen is off | The phone is under battery restrictions | Allow unrestricted battery use for Duet on the phone |
| "Away mode needs Connect over set to Auto" | Away mode works only on the `Auto` route | Set **Connect over** to Auto |
| "Duet could not listen on TCP port 47824." | The Away listener did not start | Check `duet.log` and the Windows Firewall rule `Duet Away` that setup adds |
| "Your router did not open a port. Forward TCP port 47824 to this PC." | UPnP is off or unsupported on the router | Enable UPnP, or forward TCP port 47824 to the PC by hand, or enter a custom address |
| "Your internet provider gives this network no public address, so Away mode cannot work here." | The network has no public IPv4 address, so nothing can connect to it directly | Join a relay under Settings, **Use Duet anywhere**, or enter a custom address that is reachable |
| "Can't reach the relay. Trying again." | The PC is offline or the relay is down | Open `https://<relay>/health` in a browser. It says `ok` while the relay runs |
| "This invite was used already or has expired." | An invite works once, for one day | Ask the relay's owner for a new link |
| "This PC no longer has access to …" | The relay's owner removed you, or the relay lost its data | Ask for a new invite |
| Away mode through the relay stops until the next month | You reached the relay's monthly limit, shown under Settings, **Use Duet anywhere** | Ask the owner to raise `MONTHLY_GB` |
| The picture is small or less smooth away from home | **Save mobile data** is on and the phone uses mobile data | On the phone's Home, tap the PC's name and turn **Save mobile data** off |
| Pairing, scrcpy, hands-free setup or updates do not work in Away mode | These need the same local network | Connect both devices to the same network |
| PC screen is not available on the phone | **Allow this phone to view and control this PC** is off, which is the default | Switch it on at the PC |
| PC screen ends when the PC locks | Sessions end on lock, sleep or a secure desktop unless the lock screen option is on | Switch on **Also at the lock screen and administrator prompts** if required (sleep still ends the session) |
| Copying on the phone does not reach the PC | **Safe for banking apps** is on, so automatic phone-to-PC copying is off | Use **Copy to PC**, **Send clipboard**, or turn **Safe for banking apps** off |
| A banking app refuses to open | An accessibility service is on | Keep **Safe for banking apps** on, so Duet control stays off unless the PC is controlling the phone |
| The camera is not offered on the PC | Needs Windows 11, and the installer's camera option | Run setup again and select **Offer the phone as a camera on this PC** |
| Messages cannot be read | The SMS permission is missing, or Android restricts it | Allow **Restricted settings** for Duet, then grant the SMS permission |
| Silence ringer does nothing | Do Not Disturb access is not granted | Grant Do Not Disturb access on the phone |
| The router keeps a port forward after Duet crashed | Duet removes the forward when Away mode is switched off, on exit and on the next start | Start Duet, or remove the forward in the router |
| Received file not found | Files are saved to `Downloads\Duet` on the PC and `Downloads/Duet` on the phone | Use **Open folder** under Settings |

To report a bug, open an issue with the versions on both devices and the steps to reproduce. **Copy diagnostics** is available on the Pair page and in Settings, About.
