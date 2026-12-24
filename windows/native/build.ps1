param([string]$Version = "0.0.0")
$ErrorActionPreference = "Stop"
if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)$') { throw "Version must look like 1.2.3, not '$Version'." }
$numericVersion = "$($Matches[1]),$($Matches[2]),$($Matches[3]),0"

$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
$vcvars = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find "VC\Auxiliary\Build\vcvars64.bat" | Select-Object -First 1
if (-not $vcvars) { throw "No MSVC x64 toolset found. Install Visual Studio Build Tools with the C++ x64 tools component." }

$obj = Join-Path $PSScriptRoot "obj"
$bin = Join-Path $PSScriptRoot "bin"
$stage = Join-Path $obj "stage"
$compile = @(
    "/nologo", "/std:c++20", "/W4", "/WX", "/MT", "/O2", "/Zi", "/EHsc", "/permissive-", "/utf-8", "/guard:cf", "/Zc:__cplusplus",
    "/DUNICODE", "/D_UNICODE", "/DNOMINMAX", "/DWIN32_LEAN_AND_MEAN", "/D_WIN32_WINNT=0x0A00", "/D__WRL_CLASSIC_COM_STRICT__"
)
$link = @("/DEBUG", "/OPT:REF", "/OPT:ICF", "/guard:cf", "/CETCOMPAT", "/DYNAMICBASE", "/NXCOMPAT")
$mediaFoundation = @("mfplat.lib", "mfuuid.lib", "mfreadwrite.lib", "wmcodecdspuuid.lib", "ole32.lib", "oleaut32.lib", "propsys.lib")

function Build-Binary([string]$Name, [string]$Description, [string[]]$Sources, [string[]]$Libraries, [string[]]$Options = @(), [string[]]$LinkOptions = @()) {
    $intermediate = Join-Path $obj $Name
    New-Item -ItemType Directory -Force $intermediate | Out-Null
    $resource = Join-Path $intermediate "version.res"
    Set-Content (Join-Path $intermediate "version.rc") -Encoding ascii -Value @(
        "1 VERSIONINFO",
        "FILEVERSION $numericVersion",
        "PRODUCTVERSION $numericVersion",
        "FILEOS 0x40004",
        "FILETYPE $(if ($Name.EndsWith('.dll')) { '0x2' } else { '0x1' })",
        "BEGIN",
        "  BLOCK `"StringFileInfo`"",
        "  BEGIN",
        "    BLOCK `"040904b0`"",
        "    BEGIN",
        "      VALUE `"CompanyName`", `"Project Graphite`"",
        "      VALUE `"FileDescription`", `"$Description`"",
        "      VALUE `"FileVersion`", `"$Version`"",
        "      VALUE `"InternalName`", `"$([IO.Path]::GetFileNameWithoutExtension($Name))`"",
        "      VALUE `"LegalCopyright`", `"Copyright (c) 2026 Project Graphite contributors`"",
        "      VALUE `"OriginalFilename`", `"$Name`"",
        "      VALUE `"ProductName`", `"Duet`"",
        "      VALUE `"ProductVersion`", `"$Version`"",
        "    END",
        "  END",
        "  BLOCK `"VarFileInfo`"",
        "  BEGIN",
        "    VALUE `"Translation`", 0x409, 1200",
        "  END",
        "END"
    )
    & rc.exe /nologo /fo $resource (Join-Path $intermediate "version.rc")
    if ($LASTEXITCODE) { throw "Compiling the version resource of $Name failed." }
    & cl.exe @compile @Options "/Fo$intermediate\" "/Fd$(Join-Path $intermediate 'compile.pdb')" "/Fe$(Join-Path $stage $Name)" @Sources $resource `
        /link @link @LinkOptions "/IMPLIB:$(Join-Path $obj ([IO.Path]::ChangeExtension($Name, '.lib')))" "/PDB:$(Join-Path $stage ([IO.Path]::ChangeExtension($Name, '.pdb')))" @Libraries
    if ($LASTEXITCODE) { throw "Building $Name failed." }
}

$saved = @{}
try {
    cmd /c "`"$vcvars`" >nul 2>&1 && set" | ForEach-Object {
        if ($_ -match '^([^=]+)=(.*)$') {
            $saved[$Matches[1]] = [Environment]::GetEnvironmentVariable($Matches[1], "Process")
            [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], "Process")
        }
    }
    New-Item -ItemType Directory -Force $stage, $bin | Out-Null

    $decoder = Join-Path $PSScriptRoot "shared\H264Decoder.cpp"
    $cameraLink = Join-Path $PSScriptRoot "media\CameraLink.cpp"
    $encoder = Join-Path $PSScriptRoot "shared\H264Encoder.cpp"
    $aacEncoder = Join-Path $PSScriptRoot "shared\AacEncoder.cpp"
    $aacDecoder = Join-Path $PSScriptRoot "shared\AacDecoder.cpp"
    $patternEncoder = Join-Path $PSScriptRoot "tools\Encoder.cpp"
    $toolLibraries = $mediaFoundation + @((Join-Path $obj "DuetMedia.lib"), "advapi32.lib", "user32.lib")

    Build-Binary "DuetCamera.dll" "Duet virtual camera" (@(Get-ChildItem (Join-Path $PSScriptRoot "camera") -Filter *.cpp | ForEach-Object FullName) + $decoder) `
        ($mediaFoundation + @("advapi32.lib", "runtimeobject.lib")) @("/LD") @("/DEF:$(Join-Path $PSScriptRoot 'camera\DuetCamera.def')")
    Build-Binary "DuetCameraTest.dll" "Duet virtual camera for the test harness" (@(Get-ChildItem (Join-Path $PSScriptRoot "camera") -Filter *.cpp | ForEach-Object FullName) + $decoder) `
        ($mediaFoundation + @("advapi32.lib", "runtimeobject.lib")) @("/LD", "/DDUET_TEST_PIPE") @("/DEF:$(Join-Path $PSScriptRoot 'camera\DuetCamera.def')")
    Build-Binary "DuetMedia.dll" "Duet media playback" (@(Get-ChildItem (Join-Path $PSScriptRoot "media") -Filter *.cpp | ForEach-Object FullName) + @($decoder, $encoder, $aacEncoder, $aacDecoder)) `
        ($mediaFoundation + @("mfsensorgroup.lib", "delayimp.lib", "ntdll.lib", "d3d11.lib", "dxgi.lib", "user32.lib", "gdi32.lib", "advapi32.lib", "avrt.lib", "dwmapi.lib", "shell32.lib", "windowsapp.lib", "powrprof.lib")) `
        @("/LD", "/DDUET_MEDIA_EXPORTS") @("/DELAYLOAD:mfsensorgroup.dll")
    Build-Binary "DuetFeed.exe" "Duet test feed" @((Join-Path $PSScriptRoot "tools\Feed.cpp"), $patternEncoder, $encoder, $cameraLink) ($toolLibraries + @("mfsensorgroup.lib", "delayimp.lib", "ntdll.lib")) @() @("/DELAYLOAD:mfsensorgroup.dll")
    Build-Binary "DuetGeometryTest.exe" "Duet desktop geometry test" @(Join-Path $PSScriptRoot "tools\DesktopGeometryTest.cpp") @("user32.lib")
    & (Join-Path $stage "DuetGeometryTest.exe")
    if ($LASTEXITCODE) { throw "The desktop geometry checks failed." }
    Build-Binary "DuetCameraClient.exe" "Duet camera test client" @(Join-Path $PSScriptRoot "tools\CameraClient.cpp") ($mediaFoundation + "mf.lib")
    Build-Binary "DuetLatency.exe" "Duet latency probe" @((Join-Path $PSScriptRoot "tools\Latency.cpp"), $patternEncoder, $encoder, $cameraLink, $decoder) ($toolLibraries + "mf.lib")
    $hostSources = Join-Path $PSScriptRoot "host"
    $windowsApplication = @("/SUBSYSTEM:WINDOWS", "/ENTRY:wmainCRTStartup")
    Build-Binary "DuetService.exe" "Duet desktop access service" @(Join-Path $hostSources "DuetService.cpp") `
        @("advapi32.lib", "bcrypt.lib", "shell32.lib", "ole32.lib", "wtsapi32.lib") @() ($windowsApplication + "/DEPENDENTLOADFLAG:0x800")
    Build-Binary "DuetDesktopHost.exe" "Duet desktop access helper" @(Join-Path $hostSources "DuetDesktopHost.cpp") `
        @((Join-Path $obj "DuetMedia.lib"), "advapi32.lib", "bcrypt.lib", "user32.lib", "gdi32.lib", "wtsapi32.lib", "dwmapi.lib") @() ($windowsApplication + "/DEPENDENTLOADFLAG:0xA00")
    Build-Binary "DuetHostTest.dll" "Duet desktop access test host" @(Join-Path $hostSources "HostTest.cpp") @("advapi32.lib", "bcrypt.lib") @("/LD")
    Copy-Item (Join-Path $stage "*") $bin -Force
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], "Process") }
}
Write-Output "Built $bin (version $Version)"
