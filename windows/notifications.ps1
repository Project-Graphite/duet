$notificationsVersion = "0.2.0"
$notificationsSha256 = "AFE5DCF0F163EF89DF50BF5D8632E411EB36D6DBE06FD57AAC739233EAE8F4FC"
$notificationsDll = Join-Path $PSScriptRoot "obj\graphite_notifications.dll"

if (-not (Test-Path $notificationsDll) -or (Get-FileHash $notificationsDll -Algorithm SHA256).Hash -ne $notificationsSha256) {
    New-Item -ItemType Directory -Force (Split-Path $notificationsDll) | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing "https://github.com/Project-Graphite/modules/releases/download/notifications/v$notificationsVersion/graphite_notifications.dll" -OutFile $notificationsDll
    $actual = (Get-FileHash $notificationsDll -Algorithm SHA256).Hash
    if ($actual -ne $notificationsSha256) { Remove-Item $notificationsDll; throw "graphite_notifications.dll has SHA-256 $actual, expected $notificationsSha256" }
}
