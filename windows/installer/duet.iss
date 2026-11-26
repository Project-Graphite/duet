[Setup]
AppId={{C8365C98-0A79-490F-947E-29451C267A86}
AppName=Duet
AppVersion={#AppVersion}
AppVerName=Duet {#AppVersion}
AppPublisher=Project Graphite
AppPublisherURL=https://github.com/Project-Graphite/duet
AppSupportURL=https://github.com/Project-Graphite/duet/issues
AppUpdatesURL=https://github.com/Project-Graphite/duet/releases
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Duet
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=Duet-Setup-{#AppVersion}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\Duet.exe
UninstallDisplayName=Duet
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no

[Tasks]
Name: "startup"; Description: "Start Duet when I sign in"; Check: not IsUpgrade

[Files]
Source: "{#SourceDir}\Duet.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DuetMedia.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\engine\*"; DestDir: "{app}\engine"; Flags: ignoreversion recursesubdirs
Source: "{#SourceDir}\camera\DuetCamera.dll"; DestDir: "{app}\camera"; MinVersion: 10.0.22000; Flags: ignoreversion regserver

[InstallDelete]
Type: filesandordirs; Name: "{localappdata}\Duet\engine"
Type: filesandordirs; Name: "{app}\engine"

[Icons]
Name: "{autoprograms}\Duet"; Filename: "{app}\Duet.exe"; Comment: "Your Android phone's audio, screen and notifications on this PC"

[Run]
Filename: "{app}\Duet.exe"; Parameters: "--remove-per-user-install"; Flags: runasoriginaluser
Filename: "{app}\Duet.exe"; Parameters: "--start-at-sign-in"; Tasks: startup; Flags: runasoriginaluser
Filename: "{app}\Duet.exe"; Description: "Open Duet"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{userstartup}\Duet.lnk"

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{C8365C98-0A79-490F-947E-29451C267A86}_is1';
  FilesInUse = 'Duet''s files are still in use. Quit Duet for everyone signed in to this PC (right-click the Duet icon next to the clock, then Quit) and close any app that is using the Duet camera, then try again. Restarting the PC also frees them.';

function IsUpgrade(): Boolean;
begin
  Result := RegKeyExists(HKLM, UninstallKey) or RegKeyExists(HKCU, UninstallKey);
end;

function ReleaseDuetFiles(): Boolean;
var
  App: String;
  Waited: Integer;
  ExitCode: Integer;
begin
  Result := True;
  if not DirExists(ExpandConstant('{app}')) then Exit;
  if FileExists(ExpandConstant('{app}\Duet.exe')) then
  begin
    Exec(ExpandConstant('{app}\Duet.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
    Waited := 0;
    while CheckForMutexes('Duet.App') and (Waited < 10000) do
    begin
      Sleep(250);
      Waited := Waited + 250;
    end;
  end;
  App := ExpandConstant('{app}');
  StringChangeEx(App, '''', '''''', True);
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq ''' + App + '\engine\adb.exe'' } | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null }; $ErrorActionPreference = ''Stop''; if (Test-Path ''' + App + '\camera'') { Get-Service FrameServer, FrameServerMonitor -ErrorAction SilentlyContinue | Stop-Service -Force }; Get-ChildItem ''' + App + ''' -File -Recurse -Exclude unins* | ForEach-Object { [IO.File]::Open($_.FullName, ''Open'', ''ReadWrite'', ''None'').Dispose() }"',
    '', SW_HIDE, ewWaitUntilTerminated, ExitCode) and (ExitCode = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if ReleaseDuetFiles() then
    Result := ''
  else
    Result := FilesInUse;
end;

function InitializeUninstall(): Boolean;
begin
  Result := ReleaseDuetFiles();
  if not Result then
    SuppressibleMsgBox(FilesInUse, mbError, MB_OK, IDOK);
end;
