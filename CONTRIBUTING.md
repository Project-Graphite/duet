# Contributing to Duet

Thank you for helping. This page covers building both apps, running the tests, the structure the
code follows and how to propose a change.

## Build

Duet for Windows:

- Needs Visual Studio Build Tools with the MSBuild component and the MSVC C++ x64 tools, a Windows
  SDK that has `mfvirtualcamera.h`, and Inno Setup 6 for the installer.
- `windows\build.ps1` builds `windows\bin`: `Duet.exe`, `DuetMedia.dll`, `camera\DuetCamera.dll`,
  and the pinned releases of `graphite_notifications.dll`, `graphite_mods.dll` and scrcpy (in `engine\`),
  which it downloads and checks against their SHA-256.
- `windows\build.ps1 -Setup` also builds `dist\Duet-Setup-X.Y.Z.exe`. `-Version X.Y.Z` sets the
  version; without it the latest `vX.Y.Z` tag is used.
- `windows\build.ps1 -SkipNative` skips the C++ build and takes the DLLs already in
  `windows\native\bin`. `windows\native\build.ps1` builds them on their own, with the test tools.
- The Duet camera only works once `DuetCamera.dll` is registered for the whole machine, which the
  installer does.

Duet for Android:

- Needs JDK 17 or later and the Android SDK.
- `android\gradlew.bat assembleDebug` builds the debug APK; `android\gradlew.bat testDebugUnitTest`
  runs the unit tests. Adding `--no-daemon "-Pkotlin.compiler.execution.strategy=in-process"`
  keeps Gradle and Kotlin from leaving background processes running.

Pushing a `vX.Y.Z` tag builds both and publishes a release.

## Test

`tests\e2e\run.ps1` compiles the Windows sources with the harness and runs the offline scenarios:
the real Windows code against a fake phone on loopback, with its data in a temporary folder, never
`%LOCALAPPDATA%\Duet`. Discovery is limited to loopback, so a run never finds a real phone on your
network, and the mods scenarios use a mods folder of their own. The default scenarios are listed at the top of
`run.ps1`. The screen and audio scenarios use `DuetMedia.dll` and the test tools from
`windows\native\bin`, so build the native components first. The native build also makes
`DuetCameraTest.dll`, which listens on its own test pipe so that `DuetCameraClient.exe` and
`DuetLatency.exe` can try the camera without feeding the installed Duet camera.
`-Scenarios a,b` runs only the scenarios you name, `-Keep` keeps the work folder and prints
its path, and `-Renders <folder>` saves pictures of the window there. `-Mods <folder>` builds the mods
library and the Agents mod from a checkout of the modules repository, which `fake-mods-get`,
`fake-mods-agents` and the phone scenarios with the Agents mod need. Several offline runs can go side by side.

`tests\e2e\run.ps1 -Phone` runs the phone scenarios against the debug APK installed in an Android
emulator (`emulator-5554` unless you pass `-Serial`). It clears the app's data on that emulator.

Run the unit tests and the scenarios that cover what you changed.

## Structure

Each app is a core plus one folder per feature:

- Duet for Windows: `windows\src\Core`, `windows\src\Features\<Name>`, `windows\src\Ui` and
  `windows\src\App`. Features are listed in one place, `windows\src\App\Features.cs`, and plug in
  through `windows\src\Core\Feature.cs`.
- Duet for Android: `core`, `feature\<name>` and `ui` under
  `android\app\src\main\java\com\projectgraphite\duet`. Features are listed in one place,
  `DuetApp.kt`, and plug in through `core\Feature.kt` and `core\Home.kt`.

The rules:

- A feature depends on the core only, never on another feature. Removing a feature means removing
  its folder, its line in the feature list and, on Android, its manifest entries and any entry
  point in `link` (the notification listener and the quick-settings tile live there because
  Android ties them to their class names).
- Each app has one composition point, its feature list.
- A setting both apps show is a shared setting with one owner. On Windows a feature declares it
  with `PhoneLink.Share` (owned by the PC) or `PhoneLink.SharePhone` (owned by the phone); on
  Android with `toggle` or `pick` in the feature's `settings`. Use the same id and label on both.

## Code

- Follow the patterns already in the file and the project, and match the names around you.
- No explanatory comments: let names and structure say what the code does, and put explanations in
  the pull request.
- Use the least code that fully solves the problem. Remove what your change makes unused.
- Tests represent requirements. Do not weaken, skip or delete a test to make a change pass; if a
  test is wrong, explain why in the pull request.
- Keep user-facing text plain and short, and use the same words on both apps.

## Propose a change

- For a bug, open an issue with the versions on both devices and the steps to reproduce. Attach the
  relevant lines of `%LOCALAPPDATA%\Duet\logs\duet.log` after checking them for anything private.
- For a feature, open an issue first to agree on the approach.
- Then open a pull request from a branch, describe what changed and why, and say which tests and
  scenarios you ran.
- Report security problems privately, as described in SECURITY.md.

By contributing you agree that your contribution is published under the MIT License in LICENSE.
