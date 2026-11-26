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
