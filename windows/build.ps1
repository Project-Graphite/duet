param([string]$Version, [switch]$Setup)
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

$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\Roslyn\csc.exe" | Select-Object -First 1
if (-not $csc) { throw "No C# compiler found. Install Visual Studio Build Tools with the MSBuild component." }

$framework = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$references = @(
    "mscorlib.dll", "System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll",
    "System.Web.dll", "System.Web.Extensions.dll", "System.Xaml.dll", "System.Security.dll",
    "System.Runtime.dll", "System.Threading.Tasks.dll",
    "System.Runtime.WindowsRuntime.dll", "System.Runtime.InteropServices.WindowsRuntime.dll",
    "WPF\PresentationCore.dll", "WPF\PresentationFramework.dll", "WPF\WindowsBase.dll"
) | ForEach-Object { "-reference:" + (Join-Path $framework $_) }

$kitsRoot = @("HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots", "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows Kits\Installed Roots") |
    ForEach-Object { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).KitsRoot10 } | Where-Object { $_ } | Select-Object -First 1
if (-not $kitsRoot) { $kitsRoot = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10" }
$winmd = Get-ChildItem (Join-Path $kitsRoot "UnionMetadata") -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' -and (Test-Path (Join-Path $_.FullName "Windows.winmd")) } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 | ForEach-Object { Join-Path $_.FullName "Windows.winmd" }
if (-not $winmd) { throw "No Windows.winmd found under $kitsRoot\UnionMetadata. Install a Windows 10 or 11 SDK (Visual Studio Installer, Individual components, Windows SDK)." }
$references += "-reference:$winmd"

$icon = Join-Path $PSScriptRoot "assets\app.ico"
$out = Join-Path $PSScriptRoot "bin"
Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $out "engine\adb.exe") } | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null
& $csc -nologo -noconfig -nostdlib -langversion:latest -optimize+ -platform:x64 -target:winexe -warnaserror `
    "-win32icon:$icon" "-win32manifest:$(Join-Path $PSScriptRoot 'assets\app.manifest')" "-resource:$icon,app.ico" "-out:$(Join-Path $out 'Duet.exe')" `
    @references (Get-ChildItem (Join-Path $PSScriptRoot "src") -Filter *.cs | ForEach-Object FullName) $stamp
if ($LASTEXITCODE) { throw "Build failed." }

$unpacked = Join-Path $obj "scrcpy"
if (Test-Path $unpacked) { Remove-Item $unpacked -Recurse -Force }
Expand-Archive $scrcpyZip $unpacked
$engine = Join-Path $out "engine"
New-Item -ItemType Directory -Force $engine | Out-Null
Get-ChildItem (Join-Path $unpacked "scrcpy-win64-v$scrcpyVersion") -File | Where-Object { $_.Extension -notin ".bat", ".vbs" } | Copy-Item -Destination $engine
Write-Output "Built $out (Duet.exe $Version and scrcpy $scrcpyVersion in engine)"

if ($Setup) {
    $iscc = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe")
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup" }
    $dist = Join-Path (Split-Path $PSScriptRoot) "dist"
    & $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$out" "/O$dist" (Join-Path $PSScriptRoot "installer\duet.iss")
    if ($LASTEXITCODE) { throw "Installer build failed." }
    Write-Output "Built $(Join-Path $dist "Duet-Setup-$Version.exe")"
}
