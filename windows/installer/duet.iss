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
DefaultDirName={localappdata}\Programs\Duet
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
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
Source: "{#SourceDir}\engine\*"; DestDir: "{app}\engine"; Flags: ignoreversion recursesubdirs

[InstallDelete]
Type: filesandordirs; Name: "{localappdata}\Duet\engine"
Type: filesandordirs; Name: "{app}\engine"

[Icons]
Name: "{userprograms}\Duet"; Filename: "{app}\Duet.exe"; Comment: "Your Android phone's audio, screen and notifications on this PC"
Name: "{userstartup}\Duet"; Filename: "{app}\Duet.exe"; Parameters: "--background"; Tasks: startup

[Run]
Filename: "{app}\Duet.exe"; Description: "Open Duet"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{userstartup}\Duet.lnk"

[Code]
function IsUpgrade(): Boolean;
begin
  Result := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{C8365C98-0A79-490F-947E-29451C267A86}_is1');
end;

procedure QuitRunningDuet();
var
  Adb: String;
  Waited: Integer;
  ExitCode: Integer;
begin
  if FileExists(ExpandConstant('{app}\Duet.exe')) then
    Exec(ExpandConstant('{app}\Duet.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  Waited := 0;
  while CheckForMutexes('Duet.App') and (Waited < 10000) do
  begin
    Sleep(250);
    Waited := Waited + 250;
  end;
  Adb := ExpandConstant('{app}\engine\adb.exe');
  if FileExists(Adb) then
  begin
    StringChangeEx(Adb, '''', '''''', True);
    Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -Command "Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq ''' + Adb + ''' } | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) }"',
      '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  QuitRunningDuet();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  QuitRunningDuet();
  Result := True;
end;
