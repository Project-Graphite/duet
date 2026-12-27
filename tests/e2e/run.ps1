param([switch]$Phone, [string[]]$Scenarios, [string[]]$Except, [string]$Serial = "emulator-5554", [switch]$Keep, [string]$Renders, [string]$Mods)
$ErrorActionPreference = "Stop"

$repo = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $env:TEMP $(if ($Phone) { "duet-e2e" } else { "duet-e2e-$PID" })
$data = Join-Path $work ("data-" + [Guid]::NewGuid().ToString("N"))
$driver = Join-Path $work "DuetE2E.exe"
if (-not $Scenarios) {
    $Scenarios = if ($Phone) {
        "startup", "discovery", "phone-pair-decline", "phone-pair-busy", "phone-pair-cancel", "phone-pair", "phone-grants", "phone-ring", "phone-clipboard", "phone-files",
        "phone-notification", "phone-screen-tier0", "phone-requests", "phone-setup", "phone-screen-tier1", "phone-audio", "phone-stop", "phone-camera",
        "phone-away", "phone-handover", "phone-relay", "phone-pc-screen", "phone-pc-remote", "phone-disconnect-pc", "phone-disconnect-phone", "phone-reconnect", "phone-mods", "phone-mods-page", "phone-mods-notices", "phone-mods-long", "phone-malformed", "phone-forget", "shutdown"
    } else {
        "startup", "discovery", "ui-unpaired", "settings-compat", "fake-bad-nonce", "fake-pair", "ui-bindings", "ui-palette", "fake-stream", "fake-screen", "fake-wireless-scrcpy", "fake-apps", "fake-pc-screen", "fake-pc-audio", "fake-pc-remote", "fake-mods", "fake-mods-link", "fake-mods-notices", "fake-mods-acts", "fake-mods-page", "fake-mods-handover", "fake-lock-service", "fake-audio", "fake-grants", "fake-sync", "fake-storage", "fake-clipboard-image", "fake-notifications", "fake-media", "fake-messages", "fake-calls", "fake-photos", "fake-previews", "fake-safety", "fake-contract", "ui-gallery", "ui-live", "ui-scale", "perf", "fake-update", "fake-popups", "fake-cards", "fake-features", "fake-malformed", "fake-away", "fake-handover", "fake-relay", "fake-reinstalled", "shutdown"
    }
}
$Scenarios = $Scenarios | Where-Object { $_ -notin ($Except -split ",") }

& (Join-Path $repo "tools\generate-design.ps1") -Kotlin "" -CSharp (Join-Path $repo "windows\src\Ui\Design\DesignTokens.g.cs") -Namespace Duet
. (Join-Path $repo "windows\compiler.ps1")
. (Join-Path $repo "windows\notifications.ps1")
. (Join-Path $repo "windows\mods.ps1")
if ($Mods) {
    $built = Join-Path $repo "windows\obj\mods"
    foreach ($crate in @("Cargo.toml", "-p", "graphite-mods"), @("agents\Cargo.toml")) {
        cargo build --locked --manifest-path (Join-Path $Mods $crate[0]) --target-dir $built @($crate | Select-Object -Skip 1)
        if ($LASTEXITCODE) { throw "Building $($crate[0]) failed." }
    }
    $modsDll = Join-Path $built "debug\graphite_mods.dll"
}
$references += "System.IO.Compression.dll", "System.Xml.dll", "System.Xml.Linq.dll" | ForEach-Object { "-reference:" + (Join-Path $framework $_) }

New-Item -ItemType Directory -Force $data | Out-Null
$sources = @(Get-ChildItem (Join-Path $repo "windows\src") -Filter *.cs -Recurse | Where-Object { $_.FullName -ne (Join-Path $repo "windows\src\App\Program.cs") }) + @(Get-ChildItem $PSScriptRoot -Filter *.cs) | ForEach-Object FullName
& $csc -nologo -noconfig -nostdlib -langversion:latest -platform:x64 -target:exe -warnaserror "-win32manifest:$(Join-Path $repo 'windows\assets\app.manifest')" "-resource:$(Join-Path $repo 'windows\assets\app.ico'),app.ico" `
    "-resource:$(Join-Path $repo 'CHANGELOG.md'),CHANGELOG.md" "-out:$driver" @references $sources
if ($LASTEXITCODE) { throw "Driver build failed." }

$adb = Join-Path $env:LOCALAPPDATA "Android\Sdk\platform-tools\adb.exe"
$addedRedirects = @()
$nativeTools = Join-Path $repo "windows\native\bin"
Copy-Item $notificationsDll, $modsDll $work
if (Test-Path (Join-Path $nativeTools "DuetMedia.dll")) { Copy-Item (Join-Path $nativeTools "DuetMedia.dll") $work }
$arguments = @("--data", $data, "--scenarios", ($Scenarios -join ","), "--native", $nativeTools, "--relay", (Join-Path $repo "relay\src\main.js"))
if ($Renders) { $arguments += "--renders", $Renders }
if ($Mods) {
    $agents = Join-Path $work "agents"
    New-Item -ItemType Directory -Force $agents | Out-Null
    Copy-Item (Join-Path $built "debug\graphite-agents.exe"), (Join-Path $Mods "agents\mod.json") $agents
    $arguments += "--agents", $agents
}
try {
    if ($Phone) {
        if ((& $adb -s $Serial get-state) -ne "device") { throw "$Serial is not attached. Boot the duet-test emulator first." }
        $redirects = (& $adb -s $Serial emu redir list) -join "`n"
        foreach ($redirect in "tcp:47821:47821", "udp:47822:47820") {
            if ($redirects -notmatch [regex]::Escape($redirect.Substring(0, $redirect.LastIndexOf(":")))) {
                & $adb -s $Serial emu redir add $redirect | Out-Null
                $addedRedirects += $redirect
            }
        }
        $apk = Join-Path $repo "android\app\build\outputs\apk\debug\app-debug.apk"
        if (-not (Test-Path $apk)) { throw "$apk is missing. Build the debug APK first." }
        $installed = (& $adb -s $Serial install -r $apk) -join "`n"
        if ($installed -notmatch "Success") { throw "Installing $apk failed: $installed" }
        & $adb -s $Serial shell pm clear com.projectgraphite.duet | Out-Null
        foreach ($permission in "POST_NOTIFICATIONS", "BLUETOOTH_CONNECT", "READ_SMS", "RECEIVE_SMS", "SEND_SMS", "READ_CALL_LOG", "READ_CONTACTS", "READ_PHONE_STATE", "CALL_PHONE", "ANSWER_PHONE_CALLS", "READ_MEDIA_IMAGES", "READ_MEDIA_VIDEO", "READ_MEDIA_VISUAL_USER_SELECTED") { & $adb -s $Serial shell pm grant com.projectgraphite.duet "android.permission.$permission" }
        & $adb -s $Serial shell input keyevent KEYCODE_WAKEUP
        & $adb -s $Serial shell wm dismiss-keyguard
        & $adb -s $Serial logcat -c
        Copy-Item (Join-Path $repo "windows\bin\engine") (Join-Path $work "engine") -Recurse -Force
        $arguments += "--adb", $adb, "--serial", $Serial, "--apk", $apk
    }
    & $driver @arguments
    $exitCode = $LASTEXITCODE
    if ($Phone) { & $adb -s $Serial logcat -d -v time -s Duet | Set-Content -Encoding utf8 (Join-Path $work "phone-duet.log") }
    if ($exitCode) {
        Write-Output ("--- the harness exited with 0x{0:X8}" -f $exitCode)
        $logFile = Join-Path $data "logs\duet.log"
        if (Test-Path $logFile) { Write-Output "--- last lines of $logFile"; Get-Content $logFile -Tail 40 }
    }
}
finally {
    foreach ($redirect in $addedRedirects) { & $adb -s $Serial emu redir del $redirect.Substring(0, $redirect.LastIndexOf(":")) | Out-Null }
    if ($Keep) { Write-Output "Kept $work" } else { Remove-Item $work -Recurse -Force }
}
exit $exitCode
