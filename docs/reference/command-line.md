# Command line

`Duet.exe` accepts a small set of options, used by the installer, the Startup shortcut and the Send to entries.

| Option | Description |
| :--- | :--- |
| `--background` | Starts without opening the main window. Used by the Startup shortcut and by Windows application restart |
| `--send <files...>` | Starts in the background and sends the listed files to the phone. Used by Send to and the right-click entry |
| `duet://join/<relay>#<code>` | Opens Settings with the relay invite filled in. Duet does not join until you select **Join**. Used by `duet:` links |
| `--quit` | Quits the running instance |
| `--start-at-sign-in` | Creates the Startup shortcut. Used by the installer |
| `--add-send-to` | Creates the **Duet phone** shortcut in the Send to menu. Used by the installer |

`DuetService.exe --uninstall` removes the `DuetHost` service. The uninstaller runs it.
