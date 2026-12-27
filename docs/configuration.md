# Configuration

Duet is configured through the settings pages of the two apps; it has no account. The only environment variable is `GRAPHITE_MODS`, the folder for [mods](mods.md). A relay, if you run one, is configured on its server: see the [relay guide](https://github.com/Project-Graphite/duet/tree/main/relay#settings).

## Files and folders

### Windows

| Path | Contents |
| :--- | :--- |
| `%LOCALAPPDATA%\Duet\settings.json` | Duet settings (see below), the interface size, the window position and the ids of phones on which the hands-free extras were set up |
| `%LOCALAPPDATA%\Duet\trust.json` | The paired phone: id, name, model, manufacturer, certificate fingerprint, last addresses, whether it may view and control the PC, and the pairing token encrypted with Windows Data Protection (DPAPI) |
| `%LOCALAPPDATA%\Duet\away-mapping.json` | The router port forward Duet made, present only while the forward exists |
| `%LOCALAPPDATA%\Graphite\mods` | [Mods](mods.md), one folder each, containing their settings, saved data and approved permissions. Shared with other Graphite apps that support mods. Override with `GRAPHITE_MODS` |
| `%LOCALAPPDATA%\Duet\mods` | Mods from Duet 3.0. Duet only reads them |
| Windows Credential Manager | Passwords and keys you gave to a mod |
| `%LOCALAPPDATA%\Duet\logs\duet.log` | Technical log, about 1 MB plus one older file `duet.log.old` |
| `%LOCALAPPDATA%\Duet\cache` | App icons, thumbnails and previewed files. The cache is trimmed when it passes 256 MB; previews are kept up to 2 GB per phone, least recently used deleted first |
| `Downloads\Duet` | Files received from the phone (**Open folder** under Settings opens it) |
| `Pictures\Duet` | Screenshots of the phone screen |
| `Videos\Duet` | Recordings of the phone screen |
| `HKLM\SOFTWARE\ProjectGraphite\Duet` | Whether the lock screen option is on and what the service changed in the Ctrl+Alt+Del policy |

The log does not contain notification text, clipboard text, file names, message text, phone numbers, photos or tokens. It does contain what a [mod](mods.md) writes to it. Check it before attaching it to an issue.

### Android

| Location | Contents |
| :--- | :--- |
| Duet's private app storage | Settings, install id, paired PCs (id, name, SHA-256 hash of the pairing token, Away mode state and addresses), and cached [mod](mods.md) names, last shown content and unsent queued messages |
| Android Keystore | The phone's TLS key, and one key for each relay a paired PC uses |
| `Downloads/Duet` | Files received from the PC |

Duet for Android opts out of Android cloud backup and device-to-device transfer.

## Windows settings

The following fields are stored in `settings.json` and configured on the pages listed in the last column. Less common settings are under **More options** on that page.

| Name | Type | Default | Description | Page |
| :--- | :--- | :--- | :--- | :--- |
| `ConnectOver` | `Auto`, `WiFi`, `Bluetooth` | `Auto` | Route used to reach the phone. Away mode works only with `Auto` | Settings, **Connect over** |
| `StopOnLock` | bool | `true` | End screen and audio sessions when the PC locks or sleeps | Settings, **Stop when the PC locks or sleeps** |
| `Away` | bool | `false` | Away mode. Switched on only at the PC. Joining a relay switches it on | Settings, **Away mode** |
| `Relay` | object | none | The relay this PC joined: its host, this PC's device id there, its key encrypted with DPAPI, and the phone's public key | Settings, **Join a relay** |
| `AwayDirect` | bool | `true` | Also connect directly without the relay (opens a port on the router). Turned off automatically if joining a relay enabled Away mode. Without a relay, Away mode always connects directly | Settings, **Connect directly too** |
| `AwayAddress` | string | empty | Custom address (host name or IP, optional port) the phone uses to connect directly | Settings, **Custom address** |
| `FeaturesOnly` | bool | `false` | Only selected features | Settings, **Only selected features** |
| `FeaturesSelected` | list of feature ids | empty | The features kept when `FeaturesOnly` is on | Settings |
| `Popups` | map of pop-up kind to bool | empty | Which pop-up kinds are shown: banners, messages, calls, screenshots, ringing, updates, connection, phone and errors. **Important** keeps messages, calls and ringing. Their screen position, display duration and behaviour over full-screen games are shared with other Graphite apps in `%LOCALAPPDATA%\Graphite\notifications.json` | Settings, **Pop-ups** |
| `CheckForUpdates` | bool | `true` | Check GitHub for a newer release | Settings, About |
| `ScreenMethod` | `duet`, `scrcpy` | `duet` | How the phone's screen is shown (`scrcpy` covers Wi-Fi and USB) | Screens |
| `ScreenFps` | `auto`, `30`, `60`, `90`, `120` | `auto` | Frame rate of the phone screen. `auto` follows the monitor refresh rate, from 30 to 120 | Screens |
| `ScreenSize` | `1280`, `1920`, `2560`, `native` | `1920` | Picture size in pixels | Screens |
| `ScreenQuality` | `saver`, `balanced`, `high` | `balanced` | Bitrate scale (0.5, 1, 2) for the phone screen | Screens |
| `ScreenUsb` | bool | `false` | Show the phone screen over USB with scrcpy | Screens |
| `PcScreenFps` | `auto`, `30`, `60`, `90`, `120` | `30` | Frame rate of the PC screen sent to the phone | Screens |
| `PcScreenSize` | `1280`, `1920`, `2560`, `native` | `1920` | Picture size in pixels | Screens |
| `PcScreenQuality` | `saver`, `balanced`, `high` | `saver` | Bitrate scale for the PC screen | Screens |
| `PcScreenPictures` | bool | `false` | Show small pictures of the displays on the phone's Home while PC screen is allowed | Screens |
| `AudioOver` | `WiFi`, `Bluetooth`, `Auto`, `Scrcpy` | `Auto` | How phone audio reaches the PC. `Auto` prefers paired Bluetooth and uses Wi-Fi otherwise | Audio |
| `AudioPlaybackVolume` | int | `100` | Volume of phone audio played on the PC | Audio |
| `PinnedApps` | list of package names | empty | Apps kept first on the Apps tab | Apps |
| `RecentApps` | list of package names | empty | The last 8 apps opened, shown after the pinned ones | Filled by Duet |
| `AppsPhone` | phone id | empty | The paired phone that offers apps, so the tab stays while it is disconnected | Filled by Duet |
| `CameraEnabled` | bool | `true` | Offer the phone camera to apps on the PC | Camera |
| `CameraFacing` | `Back`, `Front` | `Back` | Camera used | Camera |
| `CameraOrientation` | `auto`, `landscape`, `portrait` | `auto` | Picture orientation | Camera |
| `CameraQuality` | `saver`, `balanced`, `high` | `balanced` | Camera quality | Camera |
| `CameraFps` | int | `30` | Camera frame rate | Camera |
| `ClipboardMode` | `off`, `pcToPhone`, `phoneToPc`, `both` | `both` | Direction of automatic clipboard sync | Phone, **Clipboard sync** |
| `MirrorNotifications` | bool | `true` | Show the phone's notifications on the PC | Notifications |
| `NotificationApps` | map of package to `Off`, `Feed`, `Banner` | empty | Per-app notification choice | Notifications |
| `Hotkeys` | map of binding id to chord | empty | Overrides of the global shortcuts (see [Keyboard shortcuts](reference/shortcuts.md)) | Settings, **More options** |

Enabled mods are stored in `.apps\duet.json` in the mods folder instead of this file. `BeaconEnabled`, `BeaconFolders` and `Mods` from Duet 3.0 are migrated once to keep previously enabled mods active, then removed.

Interface settings (**Appearance**: System, Light or Dark; **Interface size**: 90, 100, 110, 125 or 150 percent; **Start Duet when I sign in**) are also on the Settings page.

## Android settings

| Setting | Default | Description |
| :--- | :--- | :--- |
| **Lock Duet** | Off | Asks for the screen lock or fingerprint when Duet is opened again |
| **Safe for banking apps** | On | Keeps the Duet control accessibility service off unless the PC is controlling the phone. Automatic phone-to-PC clipboard copying is off while it is on |
| **Use Away on mobile data** | On | Turn off to keep Away from connecting over mobile data or other metered networks |
| **Notify me about** a [mod](mods.md) | On | One for each mod that has sent a notification. For Agents it keeps what **Notify me about agents** was set to in 3.0 |
| **Save mobile data** | On | Uses less data while Away runs over mobile data or another metered network. See [Features](features.md#save-mobile-data) |

Android permissions are requested the first time a feature needs them. See [Features](features.md) and [PRIVACY.md](https://github.com/Project-Graphite/duet/blob/main/PRIVACY.md) for the list.

## Shared settings

A setting shown in both apps has one owner and syncs between the devices. A feature declares it with `PhoneLink.Share` (owned by the PC) or `PhoneLink.SharePhone` (owned by the phone) on Windows, and with `toggle` or `pick` on Android. Examples: **Only selected features**, the phone screen method and the clipboard mode. See [Architecture](architecture.md).

## Privacy switches

| Switch | Default | Where it is changed |
| :--- | :--- | :--- |
| **Allow this phone to view and control this PC** | Off | PC only. Tied to the current pairing and never writable from the phone |
| **Also at the lock screen and administrator prompts** | Off | PC only. Needs administrator approval in Windows |
| Away mode | Off | Switched on only at the PC. The phone can switch it off |
| Every [mod](mods.md) | Off | PC only. What a mod may do is shown before it is switched on |
