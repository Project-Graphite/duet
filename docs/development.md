# Development

Duet is built with its own PowerShell scripts for Windows and Gradle for Android, and tested with Gradle unit tests and an offline end-to-end harness.

## Repository layout

| Path | Purpose |
| :--- | :--- |
| `windows/src/Core` | Link, discovery, trust, TLS, streams, settings |
| `windows/src/Features/<Name>` | One folder per Windows feature |
| `windows/src/Ui` | WPF pages and design components |
| `windows/src/App` | Entry point, tray, shortcuts, feature list (`Features.cs`) |
| `windows/native` | C++ components: `media`, `camera`, `host`, `shared`, `tools` |
| `windows/installer/duet.iss` | Inno Setup script |
| `windows/build.ps1`, `windows/compiler.ps1` | Build scripts |
| `android/app/src/main/java/com/projectgraphite/duet` | Android code: `core`, `feature/<name>`, `ui`, `link`, `widget` (feature list in `DuetApp.kt`) |
| `android/app/src/test` | Android unit tests |
| `android/baselineprofile` | Baseline profile generator |
| `tests/e2e` | End-to-end harness and `run.ps1` |
| `design` | Design tokens (`tokens.json`) and icons (`icons.json`) |
| `tools/generate-design.ps1` | Generates design tokens for both apps |
| `tools/check-modules.ps1` | Checks that no feature uses another and that the core uses none |
| `legal`, `NOTICE` | Third-party licences |
| `.images` | Screenshots used by the root README |

## Requirements

| Component | Requirement |
| :--- | :--- |
| Windows build | Visual Studio Build Tools with the MSBuild component and the MSVC C++ x64 tools, a Windows SDK that has `mfvirtualcamera.h`, and Inno Setup 6 for the installer |
| Android build | JDK 17 or later and the Android SDK |

## Commands

| Command | Description |
| :--- | :--- |
| `windows\build.ps1` | Builds `windows\bin`: `Duet.exe`, `DuetMedia.dll`, `camera\DuetCamera.dll`, the service, the helper and the pinned releases of `graphite_notifications.dll`, `graphite_mods.dll` and scrcpy in `engine\` (downloaded and checked against their SHA-256) |
| `windows\build.ps1 -Setup` | Also builds `dist\Duet-Setup-X.Y.Z.exe` |
| `windows\build.ps1 -Version X.Y.Z` | Sets the version. Without it the latest `vX.Y.Z` tag is used |
| `windows\build.ps1 -SkipNative` | Skips the C++ build and uses the DLLs in `windows\native\bin` |
| `windows\native\build.ps1` | Builds the native components and test tools on their own |
| `android\gradlew.bat assembleDebug` | Builds the debug APK |
| `android\gradlew.bat testDebugUnitTest` | Runs the Android unit tests |
| `tests\e2e\run.ps1` | Runs the offline end-to-end scenarios |
| `tests\e2e\run.ps1 -Scenarios a,b` | Runs only the named scenarios |
| `tests\e2e\run.ps1 -Except a,b` | Runs the default scenarios without the named ones |
| `tests\e2e\run.ps1 -Phone` | Runs the phone scenarios against the debug APK in an Android emulator (`emulator-5554` unless `-Serial` is given). Clears the app's data there |
| `npm test` in `relay` | Runs the relay's tests. Needs Node 22.24 or later, no packages |
| `tests\e2e\run.ps1 -Keep` | Keeps the work folder and prints its path |
| `tests\e2e\run.ps1 -Renders <folder>` | Saves pictures of the window to the folder |
| `tests\e2e\run.ps1 -Mods <folder>` | Builds the mods library and the Agents mod from the `mods` folder of a checkout of [modules](https://github.com/Project-Graphite/modules) and uses them. Needs Rust. `fake-mods-get`, `fake-mods-agents` and the phone scenarios `phone-mods-agents`, `phone-mods-requests`, `phone-mods-lattice` and `phone-mods-wide` run only with it |

Adding `--no-daemon "-Pkotlin.compiler.execution.strategy=in-process"` to a Gradle command stops Gradle and Kotlin leaving background processes running.

## Tests

- The offline scenarios run the real Windows code against a fake phone on loopback, with data in a temporary folder and never `%LOCALAPPDATA%\Duet`. Discovery is limited to loopback. The mods scenarios use a folder for mods, a catalogue and an app over HTTP of their own, never `%LOCALAPPDATA%\Graphite\mods`. `fake-mods-agents` runs the real Agents mod against a fake Beacon. `fake-relay` starts the real relay on loopback and needs Node 22.24 or later.
- The screen, audio and camera scenarios use `DuetMedia.dll` and the test tools from `windows\native\bin`. Build the native components first.
- The default scenarios are listed at the top of `tests\e2e\run.ps1`. Several offline runs can go side by side, each with its own `-Scenarios`. Phone runs share the emulator, so run those one at a time.
- Android unit tests are in `android/app/src/test`.

## Continuous integration

| Workflow | Trigger | Steps |
| :--- | :--- | :--- |
| `quality.yml` | Pull requests and pushes to `main` | Windows: `tools/check-modules.ps1`, `windows/build.ps1 -Setup`, then the offline scenarios except `fake-screen` and `fake-audio`, which need a desktop with a graphics card and a sound output. Android: `./gradlew --no-daemon assembleDebug testDebugUnitTest` on JDK 21, then the release APK signed with a throwaway key and started on an emulator. Relay: its tests in its own container image |
| `release.yml` | Tags matching `v*` | Builds `Duet-Setup-<version>.exe` and `Duet-<version>.apk`, attests them and publishes the release through the organisation's reusable release workflow |
| `relay.yml` | Pushes to `main` that change `relay/` | Publishes the relay's image to `ghcr.io/project-graphite/duet/relay` and deploys the organisation's own relay. Does nothing in forks |

## Release

Pushing a `vX.Y.Z` tag builds both apps and publishes a release. Update `CHANGELOG.md` with each change.

## Conventions

- A feature depends on the core only, which `tools\check-modules.ps1` checks. What two features share goes into the core, or is passed in at the composition point. Removing a feature means removing its folder, its line in the feature list and, on Android, its manifest entries and any entry point in `link`.
- Each app has one composition point: `windows\src\App\Features.cs` and `DuetApp.kt`.
- Do not weaken, skip or delete a test to make a change pass.
- Use the same user-facing words on both apps.

See [CONTRIBUTING.md](https://github.com/Project-Graphite/duet/blob/main/CONTRIBUTING.md) for how to propose a change.
