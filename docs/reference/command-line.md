# Command line

`Duet.exe` accepts a small set of options, used by the installer, the Startup shortcut, the Send to entries and the jump list.

| Option | Description |
| :--- | :--- |
| `--background` | Starts without opening the main window. Used by the Startup shortcut and by Windows application restart |
| `--quick <id>` | Runs a quick action by feature id. Used by the taskbar jump list |
| `--send <files...>` | Starts in the background and sends the listed files to the phone. Used by Send to and the right-click entry |
| `duet://join/<relay>#<code>` | Shows Settings with the relay invite filled in. Nothing is joined until **Join** is chosen. Used by `duet:` links |
| `--quit` | Quits the running instance |
| `--start-at-sign-in` | Creates the Startup shortcut. Used by the installer |
| `--add-send-to` | Creates the **Duet phone** shortcut in the Send to menu. Used by the installer |
| `--remove-per-user-install` | Removes an earlier per-user install |

`DuetService.exe --uninstall` removes the `DuetHost` service. The uninstaller runs it.
