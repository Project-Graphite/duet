# Development

## Build

Duet for Windows needs Visual Studio Build Tools with the MSBuild component and the MSVC C++ x64 tools, a Windows SDK that has `mfvirtualcamera.h`, and Inno Setup 6 for the installer.

```powershell
windows\build.ps1
windows\build.ps1 -Setup
windows\build.ps1 -SkipNative
```

The first builds `windows\bin`, the second also builds the installer into `dist\`, and the third reuses the native DLLs already in `windows\native\bin`. The scrcpy release is downloaded and checked against its SHA-256.

Duet for Android needs JDK 17 or later and the Android SDK.

```powershell
android\gradlew.bat assembleDebug
android\gradlew.bat testDebugUnitTest
```

Pushing a `vX.Y.Z` tag builds both and publishes a release.

## Test

```powershell
tests\e2e\run.ps1
tests\e2e\run.ps1 -Scenarios a,b
tests\e2e\run.ps1 -Phone
```

The first runs the offline scenarios: the real Windows code against a fake phone on loopback, with data in a temporary folder. Discovery is limited to loopback, so it never finds a real phone. `-Scenarios` runs only the scenarios you name. `-Phone` runs the phone scenarios against the debug APK in an Android emulator and clears the app's data there.

## Structure

- Windows: `windows\src\Core`, `windows\src\Features\<Name>`, `windows\src\Ui` and `windows\src\App`. Features are listed in `windows\src\App\Features.cs`.
- Android: `core`, `feature\<name>` and `ui` under `android\app\src\main\java\com\projectgraphite\duet`. Features are listed in `DuetApp.kt`.
- A feature depends on the core only, never on another feature.

See [Architecture](architecture.md) for how the two apps talk, and the repository's `CONTRIBUTING.md` for how to propose a change.
