$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$problems = New-Object Collections.Generic.List[string]

$windows = Join-Path $root 'windows\src'
$features = Join-Path $windows 'Features'
$owners = @{}
foreach ($file in Get-ChildItem $features -Filter *.cs -Recurse) {
    foreach ($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName), '(?m)^    (?:(?:public|internal|sealed|static|abstract) )*(?:class|struct|enum|interface) (\w+)')) {
        $owners[$match.Groups[1].Value] = $file.Directory.Name
    }
}
$names = $owners.Keys -join '|'
$use = [regex]"(?<![.\w])(?:($names)(?=\.\w|>| [a-zA-Z_]\w*\s*[;=,)({])|(?:new|is|as|:) ($names)\b|\(($names)\))"
foreach ($file in @(Get-ChildItem $features -Filter *.cs -Recurse) + @(Get-ChildItem (Join-Path $windows 'Core') -Filter *.cs -Recurse)) {
    $feature = if ($file.FullName.StartsWith($features)) { $file.Directory.Name } else { 'Core' }
    $code = [regex]::Replace([IO.File]::ReadAllText($file.FullName), '"(?:[^"\\\r\n]|\\.)*"', '')
    $found = $use.Matches($code) | ForEach-Object { $_.Groups[1].Value + $_.Groups[2].Value + $_.Groups[3].Value } | Sort-Object -Unique
    foreach ($name in $found) {
        if ($owners[$name] -ne $feature) { $problems.Add("$($file.FullName.Substring($root.Length + 1)): $name belongs to Features\$($owners[$name])") }
    }
}

$package = 'com.projectgraphite.duet'
$android = Join-Path $root "android\app\src\main\java\$($package.Replace('.', '\'))"
foreach ($area in 'core', 'feature') {
    foreach ($file in Get-ChildItem (Join-Path $android $area) -Filter *.kt -Recurse) {
        $path = $file.FullName.Substring($android.Length + 1).Split('\')
        foreach ($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName), "(?m)^import $([regex]::Escape($package))\.(feature\.(\w+)|ui\.(?!design\.)\w+)\S*")) {
            if ($area -eq 'core' -or $match.Groups[2].Value -ne $path[1]) { $problems.Add("$($file.FullName.Substring($root.Length + 1)): $($match.Value)") }
        }
    }
}

if ($problems.Count) {
    $problems
    throw "$($problems.Count) uses of one feature inside another or inside the core. Move what they share to the core, or pass it in where the app is put together."
}
