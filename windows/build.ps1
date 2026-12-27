param([string]$Version, [switch]$Setup, [switch]$SkipNative)
$ErrorActionPreference = "Stop"

$scrcpyVersion = "5.0.1"
$scrcpySha256 = "B12A2C4EE8BE317422451FC7DCF8EE20A71B5EA7EF9AD73DDD825A25316227A5"

if (-not $Version) {
    $ErrorActionPreference = "Continue"
    $tag = git -C $PSScriptRoot describe --tags --abbrev=0 2>$null
    $ErrorActionPreference = "Stop"
    $Version = if ($tag -match '^v(\d+\.\d+\.\d+)$') { $Matches[1] } else { "0.0.0" }
}
$obj = Join-Path $PSScriptRoot "obj"
New-Item -ItemType Directory -Force $obj | Out-Null
$stamp = Join-Path $obj "Version.g.cs"
Set-Content $stamp -Encoding utf8 -Value @(
    "[assembly: System.Reflection.AssemblyVersion(`"$Version`")]",
    "[assembly: System.Reflection.AssemblyFileVersion(`"$Version`")]",
    "[assembly: System.Reflection.AssemblyInformationalVersion(`"$Version`")]"
)

$scrcpyZip = Join-Path $obj "scrcpy-win64-v$scrcpyVersion.zip"
if (-not (Test-Path $scrcpyZip) -or (Get-FileHash $scrcpyZip -Algorithm SHA256).Hash -ne $scrcpySha256) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing "https://github.com/Genymobile/scrcpy/releases/download/v$scrcpyVersion/scrcpy-win64-v$scrcpyVersion.zip" -OutFile $scrcpyZip
    $actual = (Get-FileHash $scrcpyZip -Algorithm SHA256).Hash
    if ($actual -ne $scrcpySha256) { Remove-Item $scrcpyZip; throw "scrcpy download has SHA-256 $actual, expected $scrcpySha256" }
}

& (Join-Path (Split-Path $PSScriptRoot) "tools\generate-design.ps1") -Kotlin "" -CSharp (Join-Path $PSScriptRoot "src\Ui\Design\DesignTokens.g.cs") -Namespace Duet
. (Join-Path $PSScriptRoot "compiler.ps1")
. (Join-Path $PSScriptRoot "notifications.ps1")
. (Join-Path $PSScriptRoot "mods.ps1")

$icon = Join-Path $PSScriptRoot "assets\app.ico"
$repository = Split-Path $PSScriptRoot
$out = Join-Path $PSScriptRoot "bin"
Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $out "engine\adb.exe") } | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null
& $csc -nologo -noconfig -nostdlib -langversion:latest -optimize+ -platform:x64 -target:winexe -warnaserror `
    "-win32icon:$icon" "-win32manifest:$(Join-Path $PSScriptRoot 'assets\app.manifest')" "-resource:$icon,app.ico" "-out:$(Join-Path $out 'Duet.exe')" `
    "-resource:$(Join-Path $repository 'CHANGELOG.md'),CHANGELOG.md" `
    @references (Get-ChildItem (Join-Path $PSScriptRoot "src") -Filter *.cs -Recurse | ForEach-Object FullName) $stamp
if ($LASTEXITCODE) { throw "Build failed." }

$unpacked = Join-Path $obj "scrcpy"
if (Test-Path $unpacked) { Remove-Item $unpacked -Recurse -Force }
Expand-Archive $scrcpyZip $unpacked
$engine = Join-Path $out "engine"
New-Item -ItemType Directory -Force $engine | Out-Null
Get-ChildItem (Join-Path $unpacked "scrcpy-win64-v$scrcpyVersion") -File | Where-Object { $_.Extension -notin ".bat", ".vbs" } | Copy-Item -Destination $engine
if (-not $SkipNative) { & (Join-Path $PSScriptRoot "native\build.ps1") -Version $Version }
$native = Join-Path $PSScriptRoot "native\bin"
Copy-Item (Join-Path $native "DuetMedia.dll"), $notificationsDll, $modsDll $out
Copy-Item (Join-Path $native "DuetService.exe"), (Join-Path $native "DuetDesktopHost.exe") $out
New-Item -ItemType Directory -Force (Join-Path $out "camera") | Out-Null
Copy-Item (Join-Path $native "DuetCamera.dll") (Join-Path $out "camera")
$legal = Join-Path $out "legal"
New-Item -ItemType Directory -Force $legal | Out-Null
"LICENSE", "NOTICE", "PRIVACY.md", "TERMS.md" | ForEach-Object { Copy-Item (Join-Path $repository $_) $legal }
Copy-Item (Join-Path $repository "legal\*") $legal
Write-Output "Built $out (Duet.exe $Version, DuetMedia.dll, DuetService.exe, DuetDesktopHost.exe, camera\DuetCamera.dll, graphite_notifications.dll $notificationsVersion, graphite_mods.dll $modsVersion and scrcpy $scrcpyVersion in engine)"

if ($Setup) {
    $iscc = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe")
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }
    $dist = Join-Path (Split-Path $PSScriptRoot) "dist"
    $assets = Join-Path $obj "installer"
    $releasesUrl = [regex]::Match((Get-Content (Join-Path $PSScriptRoot "src\Core\AppInfo.cs") -Raw), 'ReleasesUrl = "([^"]+)"').Groups[1].Value
    & (Join-Path $PSScriptRoot "tools\make-installer-assets.ps1") -OutDir $assets -Url $releasesUrl
    & $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$out" "/DAssetDir=$assets" "/DReleasesUrl=$releasesUrl" "/O$dist" (Join-Path $PSScriptRoot "installer\duet.iss")
    if ($LASTEXITCODE) { throw "Installer build failed." }
    Write-Output "Built $(Join-Path $dist "Duet-Setup-$Version.exe")"
}
