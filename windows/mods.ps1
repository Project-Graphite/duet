$modsVersion = "0.1.0"
$modsSha256 = "B8885EF944B20DEA0EF9134BECB48745DCE23D35B3362F41B3C449735ECB16B0"
$modsDll = Join-Path $PSScriptRoot "obj\graphite_mods.dll"

if (-not (Test-Path $modsDll) -or (Get-FileHash $modsDll -Algorithm SHA256).Hash -ne $modsSha256) {
    New-Item -ItemType Directory -Force (Split-Path $modsDll) | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing "https://github.com/Project-Graphite/modules/releases/download/mods/v$modsVersion/graphite_mods.dll" -OutFile $modsDll
    $actual = (Get-FileHash $modsDll -Algorithm SHA256).Hash
    if ($actual -ne $modsSha256) { Remove-Item $modsDll; throw "graphite_mods.dll has SHA-256 $actual, expected $modsSha256" }
}
